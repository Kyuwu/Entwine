using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

internal enum MailKind
{
    /// <summary> A box to meet at while pairing. It lasts minutes. </summary>
    Meet,

    /// <summary> A box that holds one side's setup for one pair. </summary>
    Box,
}

internal enum PutResult
{
    Stored,

    /// <summary> Somebody else holds that box. </summary>
    NotYours,

    /// <summary> The mailbox answered, and said no for another reason. </summary>
    Refused,

    Unreachable,
}

/// <summary> What reading some boxes gave: the ones that are new, and the ones that are as they were. The rest are not there. </summary>
internal sealed class MailRead
{
    public readonly Dictionary<string, (string Tag, byte[] Data)> Found = new(StringComparer.Ordinal);
    public readonly HashSet<string> Same = new(StringComparer.Ordinal);
}

/// <summary> A place that keeps small locked boxes under addresses. Entwine's own server is one; the tests have another. </summary>
internal interface IMailbox
{
    Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel);

    /// <summary> Null when the mailbox could not be reached. </summary>
    Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel);
}

/// <summary> The mailbox over the internet. Every call is short and gives up quickly; nothing here ever waits on the game. </summary>
internal sealed class HttpMailbox : IMailbox, IDisposable
{
    public const string DefaultAddress = "https://relay.entwine.kyuwu.com";
    private const string TokenHeader = "X-Write-Token";

    private readonly HttpClient http;
    private volatile int answered;

    /// <summary> True after the last call got an answer of any kind, false after it got none, null before the first call. </summary>
    public bool? Answered => answered switch { 1 => true, 2 => false, _ => null };

    public HttpMailbox(Uri address, string version)
    {
        http = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(8) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Entwine/{version}");
    }

    /// <summary> An address the plugin will talk to: https anywhere, or plain http on this computer for trying things out. </summary>
    public static bool TryParseAddress(string? text, out Uri address)
    {
        address = null!;
        if (!Uri.TryCreate((text ?? string.Empty).Trim().TrimEnd('/') + "/", UriKind.Absolute, out var parsed))
            return false;

        var local = parsed.IsLoopback;
        if (parsed.Scheme != Uri.UriSchemeHttps && !(parsed.Scheme == Uri.UriSchemeHttp && local))
            return false;
        if (parsed.UserInfo.Length > 0 || parsed.Query.Length > 0 || parsed.Fragment.Length > 0)
            return false;

        address = parsed;
        return true;
    }

    private static string Path(MailKind kind) => kind == MailKind.Meet ? "meet" : "box";

    /// <summary> True when an Entwine mailbox answers at the address. </summary>
    public async Task<bool> HelloAsync(CancellationToken cancel)
    {
        try
        {
            using var response = await http.GetAsync(string.Empty, cancel).ConfigureAwait(false);
            var hello = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<Hello>(cancel).ConfigureAwait(false) : null;
            var isOne = hello is { Name: "entwine-mailbox", Version: 1 };
            answered = isOne ? 1 : 2;
            return isOne;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return false;
        }
    }

    /// <summary> Whether an answer is one a mailbox gives, as opposed to whatever else may sit at the address. </summary>
    private void Note(HttpStatusCode status)
        => answered = (int)status is (>= 200 and < 300) or 400 or 403 or 413 or 429 or 507 ? 1 : 2;

    private sealed class Hello
    {
        [System.Text.Json.Serialization.JsonPropertyName("name")]
        public string? Name { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("version")]
        public int Version { get; set; }
    }

    public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"v1/{Path(kind)}/{address}") { Content = new ByteArrayContent(data) };
            request.Headers.Add(TokenHeader, token);
            using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
            Note(response.StatusCode);
            if (response.IsSuccessStatusCode)
                return PutResult.Stored;

            return response.StatusCode == HttpStatusCode.Forbidden ? PutResult.NotYours : PutResult.Refused;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return PutResult.Unreachable;
        }
    }

    public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel)
    {
        try
        {
            using var response = await http.PostAsJsonAsync($"v1/{Path(kind)}/read", new ReadBody { Ids = addresses, Have = have }, cancel).ConfigureAwait(false);
            Note(response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return null;

            var answer = await response.Content.ReadFromJsonAsync<ReadAnswer>(cancel).ConfigureAwait(false);
            if (answer == null)
                return null;

            var read = new MailRead();
            foreach (var (address, box) in answer.Found ?? [])
            {
                if (box?.Data == null || box.Etag == null)
                    continue;

                try
                {
                    read.Found[address] = (box.Etag, Convert.FromBase64String(box.Data));
                }
                catch (FormatException)
                {
                    // A box that is not what it should be is a box that is not there.
                }
            }

            foreach (var address in answer.Same ?? [])
                read.Same.Add(address);
            return read;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return null;
        }
    }

    public void Dispose() => http.Dispose();

    private sealed class ReadBody
    {
        [System.Text.Json.Serialization.JsonPropertyName("ids")]
        public IReadOnlyList<string>? Ids { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("have")]
        public IReadOnlyDictionary<string, string>? Have { get; set; }
    }

    private sealed class ReadAnswer
    {
        [System.Text.Json.Serialization.JsonPropertyName("found")]
        public Dictionary<string, AnswerBox?>? Found { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("same")]
        public List<string>? Same { get; set; }
    }

    private sealed class AnswerBox
    {
        [System.Text.Json.Serialization.JsonPropertyName("etag")]
        public string? Etag { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("data")]
        public string? Data { get; set; }
    }
}
