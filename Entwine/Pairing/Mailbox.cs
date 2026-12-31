using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

internal enum MailKind
{
    /// <summary> A box to meet at while pairing. </summary>
    Meet,

    /// <summary> A box that holds one side's setup for one pair. </summary>
    Box,

    /// <summary> A box that says what one side's hands are doing right now, for one pair. </summary>
    Live,

    /// <summary> The same as <see cref="Box"/>, and read as one, but only wanted for a while: gone ten minutes after the last write. For writing only, to a mailbox that has them (<see cref="IBriefMail"/>). </summary>
    Brief,
}

internal enum PutResult
{
    Stored,

    /// <summary> Somebody else holds that box. </summary>
    NotYours,

    /// <summary> The mailbox answered, and said no for another reason that asking again soon would not change: malformed, too large, or no room. </summary>
    Refused,

    /// <summary> No answer that settles it: the mailbox could not be reached, said to wait a moment, or something else answered in its place. </summary>
    Unreachable,
}

/// <summary> What reading some boxes gave: the ones that are new, and the ones that are as they were. </summary>
internal sealed class MailRead
{
    public readonly Dictionary<string, (string Tag, byte[] Data)> Found = new(StringComparer.Ordinal);
    public readonly HashSet<string> Same = new(StringComparer.Ordinal);

    /// <summary> For live boxes: how many milliseconds ago the mailbox says each one found was last written. </summary>
    public readonly Dictionary<string, int> Ages = new(StringComparer.Ordinal);
}

/// <summary> A mailbox that may carry live boxes: what hands are doing right now. </summary>
internal interface ILiveMail
{
    /// <summary> True when this mailbox said it carries live boxes. </summary>
    bool CarriesLive { get; }
}

/// <summary> A mailbox that may keep brief boxes, which pairing with everyone near needs: kept for a month, theirs would fill it. </summary>
internal interface IBriefMail
{
    /// <summary> True when this mailbox said it has brief boxes. </summary>
    bool KeepsBrief { get; }
}

/// <summary> A place that keeps small locked boxes under addresses. </summary>
internal interface IMailbox
{
    Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel);

    /// <summary> Null when the mailbox could not be reached. </summary>
    Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default);
}

/// <summary> A mailbox that counts the plugins with pairing on that checked in lately. </summary>
internal interface IOnlineCount
{
    /// <summary> True when this mailbox said it counts; an older one does not, and is never asked. </summary>
    bool CountsOnline { get; }

    /// <summary> Checks in (or, with <paramref name="gone"/>, checks out) and returns how many are online, or null for no answer. </summary>
    Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel);
}

/// <summary> The mailbox over the internet. </summary>
internal sealed class HttpMailbox : IMailbox, IOnlineCount, ILiveMail, IBriefMail, IDisposable
{
    public const string DefaultAddress = "https://relay.entwine.kyuwu.com";
    private const string TokenHeader = "X-Write-Token";

    /// <summary> How long a call may take before the mailbox counts as not answering. </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    /// <summary> The most an answer may hold. </summary>
    private const int MaxAnswerBytes = 1 << 20;

    private readonly HttpClient http;
    private volatile int answered;
    private volatile int holdsFor;
    private volatile bool countsOnline;
    private volatile bool carriesLive;
    private volatile bool keepsBrief;

    /// <summary> True when the greeting said this mailbox has brief boxes. </summary>
    public bool KeepsBrief => keepsBrief;

    /// <summary> True when the greeting said this mailbox carries live boxes. </summary>
    public bool CarriesLive => carriesLive;

    /// <summary> The most the online count is believed to be; anything above is no count. </summary>
    private const int MostOnline = 10_000_000;

    /// <summary> True when the greeting said this mailbox counts who is online. </summary>
    public bool CountsOnline => countsOnline;

    /// <summary> How many seconds this mailbox said it can hold a read, or zero when it cannot or has not said. </summary>
    public int HoldsFor => holdsFor;

    /// <summary> The time that goes into boxes, right even when this computer's clock is not. </summary>
    public MailClock Clock { get; }

    /// <summary> True after the last call got an answer of any kind, false after it got none, null before the first call. </summary>
    public bool? Answered => answered switch { 1 => true, 2 => false, _ => null };

    public HttpMailbox(Uri address, string version, MailClock? clock = null)
    {
        Clock = clock ?? new MailClock();
        http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None })
        {
            BaseAddress = address,
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = MaxAnswerBytes,
        };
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

    private static string Path(MailKind kind) => kind switch
    {
        MailKind.Meet => "meet",
        MailKind.Box or MailKind.Brief => "box",
        MailKind.Live => "live",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary> Where a box of a sort is written to, under the mailbox's address. </summary>
    internal static string PathOf(MailKind kind, string address) => $"v1/{Path(kind)}/{address}{(kind == MailKind.Brief ? "?brief=1" : string.Empty)}";

    /// <summary> True when an Entwine mailbox answers at the address. A greeting that fails leaves what the last good one said. </summary>
    public async Task<bool> HelloAsync(CancellationToken cancel)
    {
        using var limit = Limit(cancel, Patience);
        try
        {
            using var response = await http.GetAsync(string.Empty, limit.Token).ConfigureAwait(false);
            var hello = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<Hello>(limit.Token).ConfigureAwait(false) : null;
            var isOne = hello is { Name: "entwine-mailbox", Version: 1 };
            if (isOne)
                Clock.Heard(response.Headers.Date);
            answered = isOne ? 1 : 2;
            if (isOne)
            {
                holdsFor = Math.Clamp(hello!.Wait, 0, 60);
                countsOnline = hello.Online == 1;
                carriesLive = hello.Live == 1;
                keepsBrief = hello.Brief == 1;
            }

            return isOne;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return false;
        }
    }

    /// <summary> Checks in with the mailbox's count of who is online. </summary>
    public async Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel)
    {
        if (!countsOnline)
            return null;

        using var limit = Limit(cancel, Patience);
        try
        {
            using var response = await http.PostAsJsonAsync("v1/online", new OnlineBody { Token = token, Gone = gone }, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var answer = await response.Content.ReadFromJsonAsync<OnlineAnswer>(limit.Token).ConfigureAwait(false);
            return answer?.Online is >= 0 and <= MostOnline ? answer.Online : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException or NotSupportedException)
        {
            cancel.ThrowIfCancellationRequested();
            return null;
        }
    }

    private sealed class OnlineBody
    {
        [JsonPropertyName("token")]
        public string Token { get; set; } = string.Empty;

        [JsonPropertyName("gone")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Gone { get; set; }
    }

    private sealed class OnlineAnswer
    {
        [JsonPropertyName("online")]
        public int? Online { get; set; }
    }

    /// <summary> Whether an answer is one a mailbox gives, as opposed to whatever else may sit at the address. </summary>
    private void Note(HttpResponseMessage response)
    {
        var isOne = (int)response.StatusCode is (>= 200 and < 300) or 400 or 403 or 413 or 429 or 507;
        if (isOne)
            Clock.Heard(response.Headers.Date);
        answered = isOne ? 1 : 2;
    }

    private sealed class Hello
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("wait")]
        public int Wait { get; set; }

        [JsonPropertyName("online")]
        public int Online { get; set; }

        [JsonPropertyName("live")]
        public int Live { get; set; }

        [JsonPropertyName("brief")]
        public int Brief { get; set; }
    }

    /// <summary> The way the caller stops a call, with a time limit added to it. </summary>
    private static CancellationTokenSource Limit(CancellationToken cancel, TimeSpan after)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(after);
        return limit;
    }

    public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
    {
        using var limit = Limit(cancel, Patience);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, PathOf(kind, address)) { Content = new ByteArrayContent(data) };
            request.Headers.Add(TokenHeader, token);

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            Note(response);

            return (int)response.StatusCode switch
            {
                >= 200 and < 300 => PutResult.Stored,
                403 => PutResult.NotYours,
                400 or 413 or 507 => PutResult.Refused,
                _ => PutResult.Unreachable,
            };
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return PutResult.Unreachable;
        }
    }

    public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
    {
        var seconds = hold > TimeSpan.Zero ? Math.Max(1, (int)hold.TotalSeconds) : 0;
        using var limit = Limit(cancel, Patience + TimeSpan.FromSeconds(seconds));
        try
        {
            using var response = await http.PostAsJsonAsync($"v1/{Path(kind)}/read", new ReadBody { Ids = addresses, Have = have, Wait = seconds }, limit.Token).ConfigureAwait(false);
            Note(response);
            if (!response.IsSuccessStatusCode)
                return null;

            var answer = await response.Content.ReadFromJsonAsync<ReadAnswer>(limit.Token).ConfigureAwait(false);
            if (answer == null)
                return null;

            var asked = new HashSet<string>(addresses, StringComparer.Ordinal);
            var read = new MailRead();
            foreach (var (address, box) in answer.Found ?? [])
            {
                if (!asked.Contains(address) || box?.Data == null || box.Etag == null)
                    continue;

                try
                {
                    read.Found[address] = (box.Etag, Convert.FromBase64String(box.Data));
                    if (box.Age is >= 0)
                        read.Ages[address] = box.Age.Value;
                }
                catch (FormatException)
                {
                }
            }

            foreach (var address in answer.Same ?? [])
            {
                if (asked.Contains(address))
                    read.Same.Add(address);
            }

            return read;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            return null;
        }
    }

    public void Dispose() => http.Dispose();

    private sealed class ReadBody
    {
        [JsonPropertyName("ids")]
        public IReadOnlyList<string>? Ids { get; set; }

        [JsonPropertyName("have")]
        public IReadOnlyDictionary<string, string>? Have { get; set; }

        [JsonPropertyName("wait")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Wait { get; set; }
    }

    private sealed class ReadAnswer
    {
        [JsonPropertyName("found")]
        public Dictionary<string, AnswerBox?>? Found { get; set; }

        [JsonPropertyName("same")]
        public List<string>? Same { get; set; }
    }

    private sealed class AnswerBox
    {
        [JsonPropertyName("etag")]
        public string? Etag { get; set; }

        [JsonPropertyName("data")]
        public string? Data { get; set; }

        [JsonPropertyName("age")]
        public int? Age { get; set; }
    }
}
