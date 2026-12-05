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
    /// <summary> A box to meet at while pairing. It lasts minutes. </summary>
    Meet,

    /// <summary> A box that holds one side's setup for one pair. </summary>
    Box,

    /// <summary> A box that says what one side's hands are doing right now, for one pair. It lasts seconds. Only a mailbox that says it carries them has any. </summary>
    Live,
}

internal enum PutResult
{
    Stored,

    /// <summary> Somebody else holds that box. </summary>
    NotYours,

    /// <summary> The mailbox answered, and said no for another reason that asking again soon would not change: malformed, too large, or no room. </summary>
    Refused,

    /// <summary> No answer that settles it: the mailbox could not be reached, said to wait a moment, or something else answered in its place. Worth trying again. </summary>
    Unreachable,
}

/// <summary> What reading some boxes gave: the ones that are new, and the ones that are as they were. The rest are not there. </summary>
internal sealed class MailRead
{
    public readonly Dictionary<string, (string Tag, byte[] Data)> Found = new(StringComparer.Ordinal);
    public readonly HashSet<string> Same = new(StringComparer.Ordinal);

    /// <summary> For live boxes: how many milliseconds ago the mailbox says each one found was last written. </summary>
    public readonly Dictionary<string, int> Ages = new(StringComparer.Ordinal);
}

/// <summary> A mailbox that may carry live boxes: what hands are doing right now. An older one does not, and is never asked. </summary>
internal interface ILiveMail
{
    /// <summary> True when this mailbox said it carries live boxes. </summary>
    bool CarriesLive { get; }
}

/// <summary> A place that keeps small locked boxes under addresses. Entwine's own server is one; the tests have another. </summary>
internal interface IMailbox
{
    Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel);

    /// <summary> Null when the mailbox could not be reached. </summary>
    /// <param name="hold">
    /// How long the mailbox may keep the answer back while nothing in it would be new. It then answers the moment
    /// one of the boxes is written. A mailbox that cannot do that answers at once, as if nothing had been asked.
    /// </param>
    Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default);
}

/// <summary>
/// A mailbox that counts the plugins with pairing on that checked in lately. Each plugin sends a random token made
/// when pairing went on; no name, no box, nothing else.
/// </summary>
internal interface IOnlineCount
{
    /// <summary> True when this mailbox said it counts; an older one does not, and is never asked. </summary>
    bool CountsOnline { get; }

    /// <summary> Checks in (or, with <paramref name="gone"/>, checks out) and returns how many are online, or null for no answer. Never throws but for cancelling. </summary>
    Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel);
}

/// <summary>
/// The mailbox over the internet. Every call gives up quickly, except a read that asked to be held: that one
/// waits as long as it asked for and a little more. Nothing here ever waits on the game.
/// </summary>
internal sealed class HttpMailbox : IMailbox, IOnlineCount, ILiveMail, IDisposable
{
    public const string DefaultAddress = "https://relay.entwine.kyuwu.com";
    private const string TokenHeader = "X-Write-Token";

    /// <summary> How long a call may take before the mailbox counts as not answering. </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The most an answer may hold. The largest a mailbox gives is a read of 64 full boxes, about 400 KB; anything
    /// larger is given up on as it comes in, before it can fill the game's memory.
    /// </summary>
    private const int MaxAnswerBytes = 1 << 20;

    private readonly HttpClient http;
    private volatile int answered;
    private volatile int holdsFor;
    private volatile bool countsOnline;
    private volatile bool carriesLive;

    /// <summary> True when the greeting said this mailbox carries live boxes. </summary>
    public bool CarriesLive => carriesLive;

    /// <summary> The most the online count is believed to be; anything above is no count. </summary>
    private const int MostOnline = 10_000_000;

    /// <summary> True when the greeting said this mailbox counts who is online. </summary>
    public bool CountsOnline => countsOnline;

    /// <summary> How many seconds this mailbox said it can hold a read, or zero when it cannot or has not said. </summary>
    public int HoldsFor => holdsFor;

    /// <summary> True after the last call got an answer of any kind, false after it got none, null before the first call. </summary>
    public bool? Answered => answered switch { 1 => true, 2 => false, _ => null };

    public HttpMailbox(Uri address, string version)
    {
        // Each call brings its own limit, because a held read is meant to take long. A mailbox that sends the plugin
        // elsewhere is not followed: boxes and their write tokens go to the address the user gave, and nowhere else.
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

    // Every sort by its own name: a sort the mailbox does not know must never land among the setups.
    private static string Path(MailKind kind) => kind switch
    {
        MailKind.Meet => "meet",
        MailKind.Box => "box",
        MailKind.Live => "live",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary> Where a box of a sort is written to, under the mailbox's address. For the tests. </summary>
    internal static string PathOf(MailKind kind, string address) => $"v1/{Path(kind)}/{address}";

    /// <summary> True when an Entwine mailbox answers at the address. </summary>
    public async Task<bool> HelloAsync(CancellationToken cancel)
    {
        using var limit = Limit(cancel, Patience);
        try
        {
            using var response = await http.GetAsync(string.Empty, limit.Token).ConfigureAwait(false);
            var hello = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<Hello>(limit.Token).ConfigureAwait(false) : null;
            var isOne = hello is { Name: "entwine-mailbox", Version: 1 };
            answered = isOne ? 1 : 2;
            holdsFor = isOne ? Math.Clamp(hello!.Wait, 0, 60) : 0;
            countsOnline = isOne && hello!.Online == 1;
            carriesLive = isOne && hello!.Live == 1;
            return isOne;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException)
        {
            cancel.ThrowIfCancellationRequested();
            answered = 2;
            countsOnline = false;
            carriesLive = false;
            return false;
        }
    }

    /// <summary>
    /// Checks in with the mailbox's count of who is online. Whatever goes wrong is simply no number: it says nothing
    /// about whether the mailbox can be reached, and nothing goes in the log.
    /// </summary>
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
    private void Note(HttpStatusCode status)
        => answered = (int)status is (>= 200 and < 300) or 400 or 403 or 413 or 429 or 507 ? 1 : 2;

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

            // Only the status counts; whatever comes with it is left unread.
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            Note(response.StatusCode);

            // The mailbox's own no is final: not this computer's box, malformed, too large, or no room. Being told to
            // wait, and whatever answers in its place while it restarts, count as not reached: the write is tried again.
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
            Note(response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return null;

            var answer = await response.Content.ReadFromJsonAsync<ReadAnswer>(limit.Token).ConfigureAwait(false);
            if (answer == null)
                return null;

            // Only the boxes that were asked about: whatever else an answer holds is left out.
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
                    // A box that is not what it should be is a box that is not there.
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
