using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using Entwine.Pairing;
using Entwine.Relay;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Entwine.Tests;

/// <summary>
/// The count of who is online: the mailbox's side (tokens counted for a few minutes, then forgotten; one caller
/// cannot make the number what it likes), through the real server, and the plugin against an older mailbox that
/// does not count, which must simply show nothing.
/// </summary>
internal static class OnlineTests
{
    private static string TokenOf(int i) => i.ToString("x32");

    public static void Run(T t)
    {
        Counting(t);
        ThroughTheRealServer(t);
        OlderMailbox(t);
    }

    private static void Counting(T t)
    {
        var now = 0L;
        var presence = new Presence(() => now);
        presence.Seen(TokenOf(1), "198.51.100.1");
        presence.Seen(TokenOf(2), "198.51.100.2");
        var twice = presence.Seen(TokenOf(2), "198.51.100.2");
        t.Check("online: each plugin counts once, however often it checks in", twice == 2 && presence.Count == 2);

        // One checks in every minute, the other stops: the other runs out after a while, and is forgotten.
        var window = (long)Presence.CountsFor.TotalMilliseconds;
        now += 60_000;
        presence.Seen(TokenOf(1), "198.51.100.1");
        now += 60_000;
        presence.Seen(TokenOf(1), "198.51.100.1");
        var stillTwo = presence.Count;
        now += window - 120_000 + 1;
        t.Check("online: one that stopped checking in runs out after a few minutes, and is forgotten", stillTwo == 2 && presence.Count == 1 && presence.Held == 1);
        now += window;
        presence.Sweep();
        t.Check("online: and in the end so does the other; nothing is held any more", presence.Count == 0 && presence.Held == 0);

        // Checking out counts at once, but only from the address that checked in.
        presence.Seen(TokenOf(3), "198.51.100.3");
        var notTheirs = presence.Gone(TokenOf(3), "203.0.113.9");
        var theirs = presence.Gone(TokenOf(3), "198.51.100.3");
        t.Check("online: checking out counts at once, and only from the one who checked in", notTheirs == 1 && theirs == 0);

        // One address cannot make the number whatever it likes.
        for (var i = 0; i < 100; i++)
            presence.Seen(TokenOf(100 + i), "203.0.113.7");
        var capped = presence.Count;
        presence.Seen(TokenOf(999), "203.0.113.8");
        t.Check($"online: one address adds at most {Presence.MaxPerCaller}, others still count", capped == Presence.MaxPerCaller && presence.Count == Presence.MaxPerCaller + 1);

        // A token stays with the address that sent it first. From another address it is a new one there, counted
        // under that address's cap until the old one runs out; it is not taken away from the first.
        presence.Seen(TokenOf(999), "203.0.113.200");
        presence.Seen(TokenOf(500), "203.0.113.8");
        var notMoved = presence.Gone(TokenOf(999), "203.0.113.8");
        t.Check("online: a token sent from another address counts there as a new one, and stays with the first",
            presence.Count == Presence.MaxPerCaller + 2 && notMoved == Presence.MaxPerCaller + 2);

        // Once the address's tokens run out, it may add new ones again.
        now += window + 1;
        presence.Seen(TokenOf(300), "203.0.113.7");
        t.Check("online: once they run out, that address counts again", presence.Count == 1);

        // Two addresses cannot add more than twice the cap between them, however they send each other's tokens.
        now += window + 1;
        presence.Sweep();
        const string A = "198.51.100.50", B = "198.51.100.51";
        for (var i = 0; i < 40; i++)
        {
            presence.Seen(TokenOf(1000 + i), A);
            presence.Seen(TokenOf(1000 + i), B);
            presence.Seen(TokenOf(2000 + i), B);
            presence.Seen(TokenOf(2000 + i), A);
        }

        var two = presence.Count;
        for (var i = 0; i < 40; i++)
        {
            presence.Seen(TokenOf(1000 + i), B);
            presence.Seen(TokenOf(2000 + i), A);
        }

        t.Check($"online: two addresses together add at most twice the cap ({two}, {presence.Count})",
            two == 2 * Presence.MaxPerCaller && presence.Count == 2 * Presence.MaxPerCaller);

        // A full address: a known token of another address is refused there, and still counts once, where it was.
        now += window + 1;
        presence.Sweep();
        for (var i = 0; i < Presence.MaxPerCaller; i++)
            presence.Seen(TokenOf(3000 + i), A);
        presence.Seen(TokenOf(4000), B);
        var refused = presence.Seen(TokenOf(4000), A);
        t.Check("online: a full address cannot take on another's token", refused == Presence.MaxPerCaller + 1 && presence.Gone(TokenOf(4000), B) == Presence.MaxPerCaller);
    }

    private static void ThroughTheRealServer(T t)
    {
        var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"]);
        app.StartAsync().Wait();
        try
        {
            var url = app.Urls.First();
            HttpMailbox.TryParseAddress(url, out var address);
            using var one = new HttpMailbox(address, "test");
            using var two = new HttpMailbox(address, "test");
            var before = one.OnlineAsync(TokenOf(1), false, CancellationToken.None).Result;
            t.Check("real server: before the greeting, nobody is asked", before == null && !one.CountsOnline);

            var greeted = one.HelloAsync(CancellationToken.None).Result && two.HelloAsync(CancellationToken.None).Result;
            t.Check("real server: its greeting says it counts who is online", greeted && one.CountsOnline && two.CountsOnline);

            var first = one.OnlineAsync(TokenOf(1), false, CancellationToken.None).Result;
            var second = two.OnlineAsync(TokenOf(2), false, CancellationToken.None).Result;
            var again = one.OnlineAsync(TokenOf(1), false, CancellationToken.None).Result;
            var gone = two.OnlineAsync(TokenOf(2), true, CancellationToken.None).Result;
            t.Check($"real server: two plugins check in and are counted, once each; one checks out ({first}, {second}, {again}, {gone})",
                first == 1 && second == 2 && again == 2 && gone == 1);

            // What is no check-in is turned away, and none of it touches whether the mailbox counts as there.
            using var http = new HttpClient { BaseAddress = new Uri(url) };
            var bad = http.PostAsJsonAsync("v1/online", new { token = "not-a-token" }).Result.StatusCode;
            var none = http.PostAsJsonAsync("v1/online", new { gone = true }).Result.StatusCode;
            var junk = http.PostAsync("v1/online", new StringContent("{", Encoding.UTF8, "application/json")).Result.StatusCode;
            var large = http.PostAsync("v1/online", new StringContent("{\"token\":\"" + new string('a', 400) + "\"}", Encoding.UTF8, "application/json")).Result.StatusCode;
            var plain = http.PostAsync("v1/online", new StringContent(TokenOf(5), Encoding.UTF8, "text/plain")).Result.StatusCode;
            t.Check($"real server: what is no check-in is turned away ({(int)bad}, {(int)none}, {(int)junk}, {(int)large}, {(int)plain})",
                (int)bad == 400 && (int)none == 400 && (int)junk == 400 && (int)large == 413 && (int)plain == 415 && one.Answered == true);
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }

    /// <summary> A mailbox from before the count: it does not say it counts, and has no such address. Nothing must go wrong. </summary>
    private static void OlderMailbox(T t)
    {
        var asked = 0;
        var says = "{\"name\":\"entwine-mailbox\",\"version\":1,\"wait\":25}";
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Run(async context =>
        {
            if (context.Request.Path.Value == "/v1/online")
                Interlocked.Increment(ref asked);

            if (context.Request.Path.Value == "/" && context.Request.Method == "GET")
            {
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(says);
                return;
            }

            context.Response.StatusCode = 404;
        });

        app.StartAsync().Wait();
        try
        {
            HttpMailbox.TryParseAddress(app.Urls.First(), out var address);
            using var mailbox = new HttpMailbox(address, "test");
            var hello = mailbox.HelloAsync(CancellationToken.None).Result;
            var count = mailbox.OnlineAsync(TokenOf(1), false, CancellationToken.None).Result;
            t.Check("older mailbox: it does not say it counts, so it is never asked, and there is no number", hello && !mailbox.CountsOnline && count == null && asked == 0 && mailbox.Answered == true);

            // One that says it counts but then has nothing there: no number, and still a mailbox that answers.
            says = "{\"name\":\"entwine-mailbox\",\"version\":1,\"wait\":25,\"online\":1}";
            mailbox.HelloAsync(CancellationToken.None).Wait();
            var missing = mailbox.OnlineAsync(TokenOf(1), false, CancellationToken.None).Result;
            t.Check("mailbox that says it counts but does not: no number, and it still counts as answering",
                mailbox.CountsOnline && missing == null && asked == 1 && mailbox.Answered == true);
        }
        finally
        {
            app.StopAsync().Wait();
            app.DisposeAsync().AsTask().Wait();
        }
    }
}
