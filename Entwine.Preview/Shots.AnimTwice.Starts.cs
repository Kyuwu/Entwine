using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What somebody picked for a pair's animations, between two whole plugins (see Shots.AnimTwice.cs): one that just starts and how it is stopped, the tick that says yes for good, never, and
/// nothing for adults. </summary>
internal static partial class Shots
{
    /// <summary> With ENTWINE_EVENING "just starts" these alone. </summary>
    private static IEnumerable<Evening> Starting(string root)
        =>
        [
            new("just starts", root, [60, 90], [60, 45], JustStarts),
            new("just starts, the next ones", root, [60, 90], [60, 45], StartsNextOnes),
            new("just starts, and set closer", root, [60, 90], [60, 45], StartsCloser),
            new("just starts, and Stop", root, [60, 90], [60, 45], StartStopped),
            new("just starts, and Ask me again", root, [60, 90], [60, 45], StartAskedAgain),
            new("just starts, everyday ones only, and the tick", root, [60, 90], [60, 45], StartsWithTheTick),
            new("just starts, not with adult content off", root, [60, 90], [60, 45], StartsNotWithout),
            new("just starts, not while she is at something else", root, [60, 90], [60, 45], StartsNotBusy),
            new("just starts, never", root, [60, 90], [60, 45], StartsNeverAtAll),
            new("just starts, nothing 18+", root, [60, 90], [60, 45], NothingAdult),
            new("just starts, paused", root, [60, 90], [60, 45], StartsPaused),
            new("just starts, paused in a round", root, [60, 90], [60, 45], StartsPausedInARound),
        ];

    /// <summary> The pair of this one's user with somebody, as their settings have it. </summary>
    private static PairLink LinkTo(this Computer who, Computer whom) => who.Game.Config.Links!.First(link => link.Identity == whom.Game.Identity);

    private static void PickPlays(this Computer who, Computer whom, PairPlays plays) => who.With(() => who.Game.Pairing.PickPlays(who.LinkTo(whom), plays));

    private static void Pick(this Computer who, Computer whom, Action<PairRule> how) => who.With(() => who.Game.Pairing.Pick(who.Game.Identity, whom.Game.Identity, how));

    /// <summary> A toast that says one begins by itself. </summary>
    private static bool SaysStarts(this Toast? toast, string title) => toast is { Kind: ToastKind.Request, Message: "", Left: not null, Tick: null } && toast.Title == title && toast.Actions.Select(a => a.Label).SequenceEqual(["Stop", "Ask me again"]);

    private static IEnumerable<Wait> JustStarts(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Everyday);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        var from = Environment.TickCount64;
        var (said, left) = (m.Toast.SaysStarts($"Aria starts {AnimHug}"), m.Toast?.Left);
        e.Check($"nobody is asked: she sees \"{m.Toast?.Title}\" with a bar that runs down ({left:F2}) and {string.Join(" and ", m.Toast?.Actions.Select(x => x.Label) ?? [])}, and Overview asks nothing", e.Came && said && left > 0.8f && m.Service.Asks == null);
        yield return Evening.For(2.4);
        e.Check($"until it has run down he hears nothing and nothing is laid (\"{a.Words}\", {m.Toast?.Left:F2} left)", a.Words == "Waiting for Mira" && !a.EverLaid && !m.EverLaid && m.Toast?.Left is > 0.05f and < 0.8f && a.Game.Pairing.Anims.Duet == null);
        yield return new Wait(() => m.Game.Pairing.Anims.Duet != null, 8.0);
        var took = (Environment.TickCount64 - from) / 1000.0;
        yield return e.BothPlay();
        e.Check(FormattableString.Invariant($"after {took:F1} s it begins on both (\"{a.Words}\", \"{m.Words}\"), and the toast is gone"), e.Came && took is > 2.7 and < 8.0 && m.Words == $"{AnimHug} with Aria Vale" && m.Toast == null && a.Questions == 0 && m.Questions == 1);

        // Another one of his has its three seconds too; Stop by her hand has him ask again.
        a.Click(AnimBench, m);
        yield return new Wait(() => m.Toast.SaysStarts($"Aria starts {AnimBench}"), 9.0);
        var next = e.Came;
        yield return Evening.For(2.0);
        next &= m.Toast != null && m.Words == $"{AnimHug} with Aria Vale" && m.Playing && a.Playing;
        yield return new Wait(() => m.Words.StartsWith(AnimBench, StringComparison.Ordinal) && m.Service.State == AnimState.Playing, 6.0);
        e.Check("the next one while it plays is seen three seconds before as well, and the one before goes on until then", next && e.Came && m.Questions == 2);
        m.Stop();
        yield return e.AllHome();
        e.Check($"Stop ends it for both, and he asks again from then on ({m.LinkTo(a).AsksAgain}, {m.LinkTo(a).Yes})", e.Came && m.LinkTo(a) is { AsksAgain: true, Yes: PairPlays.Everyday });
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast != null, 9.0);
        e.Check($"so the next one is a question, with no tick, as the yes is still there (\"{m.Toast?.Message}\")", e.Came && m.Toast is { Title: "Play together", Tick: null, Left: null } && m.Service.Asks != null);
        m.Press("Accept");
        yield return e.BothPlay();
        e.Check("and her yes to it is one for good again", e.Came && !m.LinkTo(a).AsksAgain);

        // He stops, and she walks off with the next: neither has him ask again. A frame that hangs counts for little of the three seconds, so on a busy computer they take longer.
        a.Stop();
        yield return e.AllHome();
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast.SaysStarts($"Aria starts {AnimHug}"), 9.0);
        var again = e.Came;
        yield return e.BothPlay();
        yield return Evening.For(0.6);
        m.Walks(0.6f);
        yield return e.AllHome();
        e.Check("it just starts once more, and a step ends it without taking anything back", again && e.Came && !m.LinkTo(a).AsksAgain);
    }

    /// <summary> In a real round of the two, that came with the first one: his next one just starts too. And her pick holds for the very next. </summary>
    private static IEnumerable<Wait> StartsNextOnes(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        yield return e.Meet();
        a.Click(AnimJoined, m);
        yield return e.BothPlay();
        var plays = e.Came;
        yield return new Wait(() => m.Game.Plugin.Intimate.State is { Active: true, Solo: false }, 8.0);
        var round = e.Came;
        yield return Evening.For(1.0);
        a.Click(AnimBench, m);
        yield return new Wait(() => m.Toast is { Title.Length: > 0, Load: null }, 9.0);
        var title = m.Toast?.Title;
        var starts = m.Toast.SaysStarts($"Aria starts {AnimBench}");
        yield return new Wait(() => m.Words.StartsWith(AnimBench, StringComparison.Ordinal) && m.Service.State == AnimState.Playing, 8.0);
        e.Check($"in the round the two have in his first one the next is not asked but seen (\"{title}\", {plays}, {round}), and plays", plays && round && starts && e.Came);

        yield return Evening.For(1.0);
        m.PickPlays(a, PairPlays.Ask);
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast is { Title: "Play together", Left: null } || m.Words.StartsWith(AnimHug, StringComparison.Ordinal), 9.0);
        yield return Evening.For(3.5);
        e.Check($"Ask me picked while it plays: the very next is a question, and nothing else begins (\"{m.Toast?.Title}\", \"{m.Words}\")", m.Toast is { Title: "Play together" } && m.Words.StartsWith(AnimBench, StringComparison.Ordinal) && m.Playing);
    }

    /// <summary> He starts one in which they stand a step apart, and then sets the two so close that it shows something else. </summary>
    private static IEnumerable<Wait> StartsCloser(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Everyday);
        m.Pick(a, rule => rule.Close = PairClose.Everyday);
        yield return e.Meet();
        a.Click(AnimStep, m);
        yield return e.BothPlay();
        var (plays, close, nearest) = (e.Came, new LineUpOffset(-0.75f, 0f, 0f, 0f), float.MaxValue);
        m.Seen += () => nearest = m.Playing ? MathF.Min(nearest, System.Numerics.Vector3.Distance(m.Own.Character.WorldNow("j_kosi"), m.Partner.Character.WorldNow("j_kosi"))) : nearest;
        void Closer() => a.With(() => a.Game.Plugin.Tools.ViewOf(a.Game.Plugin.Tools.Who(m.Name)).LineUp.Place!(close, true));
        bool Back() => a.Layer.Apart.Kept.Near(default) && m.Layer.Apart.Kept.Near(default) && nearest > 0.9f && a.Playing && m.Playing;

        yield return Evening.For(0.5);
        Closer();
        yield return Evening.For(2.5);
        e.Check(FormattableString.Invariant($"with nothing 18+ picked it never is so on her screen ({nearest:F2} m between them at the least), and on his it goes back"), plays && Back());
        m.Pick(a, rule => rule.Close = PairClose.All);
        yield return Evening.For(0.5);
        Closer();
        yield return Evening.For(2.5);
        e.Check(FormattableString.Invariant($"nor with a yes to his everyday ones, as that is no yes to this ({nearest:F2} m)"), plays && Back());
        m.PickPlays(a, PairPlays.Always);
        yield return Evening.For(0.5);
        Closer();
        yield return new Wait(() => a.Layer.Apart.Kept.Near(close) && m.Layer.Apart.Kept.Near(close), 4.0);
        e.Check("with a yes to all of them it is as he has it", plays && e.Came && a.Playing && m.Playing);
    }

    private static IEnumerable<Wait> StartStopped(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        yield return Evening.For(1.0);
        m.Press("Stop");
        yield return new Wait(() => a.Words == "Mira said no.", 4.0);
        e.Check($"Stop before it begins: he reads \"{a.Words}\", as after any no", e.Came);
        yield return Evening.For(4.0);
        e.Check($"nothing of it was ever on anybody, and he asks again (\"{a.WhyNot(m)}\")", !a.EverLaid && !m.EverLaid && m.LinkTo(a) is { AsksAgain: true, Yes: PairPlays.Always } && m.Questions == 1 && a.WhyNot(m).StartsWith("They said no.", StringComparison.Ordinal));
    }

    private static IEnumerable<Wait> StartAskedAgain(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        yield return e.Meet();
        a.Click(AnimJoined, m);
        yield return e.Asked(m);
        var said = m.Toast.SaysStarts($"Aria starts {AnimJoined} (18+)");
        yield return Evening.For(1.5);
        m.Press("Ask me again");
        e.Check($"\"Ask me again\": the yes is gone and the very same one is a question at once (\"{m.Toast?.Title}\")", said && m.LinkTo(a) is { Yes: PairPlays.Ask, AsksAgain: false } && m.Toast is { Title: "Play together (18+)", Left: null, Tick.On: false } && m.Service.Asks != null && m.Service.AskLeft > 28f);
        yield return Evening.For(4.0);
        e.Check("it waits for her, and nothing begins meanwhile", !m.EverLaid && !a.EverLaid && m.Toast != null && a.Words == "Waiting for Mira");
        m.Press("Accept");
        yield return e.BothPlay();
        e.Check("then Accept plays it, for this once", e.Came && m.LinkTo(a).Yes == PairPlays.Ask);
    }

    private static IEnumerable<Wait> StartsWithTheTick(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        e.Check($"as it comes he asks, and there is a tick that is off (\"{m.Toast?.Tick?.Label}\", \"{m.Toast?.Tick?.Tip}\")",
            m.Toast is { Title: "Play together", Tick: { On: false, Label: "Next time without asking" } } && m.Toast.Tick.Tip.Contains("everyday", StringComparison.Ordinal)
            && m.Toast.Tick.Tip.EndsWith("\nThe next ones follow at once until one of you stops. After that you get 3 seconds to stop each one.", StringComparison.Ordinal) && m.LinkTo(a).Yes == PairPlays.Ask);
        m.With(() => m.Toast!.Tick!.On = true);
        m.Press("Accept");
        yield return e.BothPlay();
        e.Check("Accept with the tick: a yes to his everyday ones, kept", e.Came && m.LinkTo(a).Yes == PairPlays.Everyday);
        a.Stop();
        yield return e.AllHome();
        a.Click(AnimJoined, m);
        yield return new Wait(() => m.Toast != null, 9.0);
        e.Check($"one for adults is asked all the same (\"{m.Toast?.Title}\"), and its tick is for all of them (\"{m.Toast?.Tick?.Tip}\")", e.Came && m.Toast is { Title: "Play together (18+)", Tick.On: false } && m.Toast.Tick.Tip.Contains("18+ ones too", StringComparison.Ordinal));
        m.With(() => m.Toast!.Tick!.On = true);
        m.Press("Accept");
        yield return e.BothPlay();
        var plays = e.Came;
        a.Stop();
        yield return e.AllHome();

        // The round that began with it is over by itself in a while.
        yield return new Wait(() => !m.Game.Plugin.Intimate.State.Active, 20.0);
        a.Click(AnimJoined, m);
        yield return new Wait(() => m.Toast != null, 9.0);
        e.Check($"after that one for adults just starts too (\"{m.Toast?.Title}\")", plays && e.Came && m.LinkTo(a).Yes == PairPlays.Always && m.Toast.SaysStarts($"Aria starts {AnimJoined} (18+)"));
    }

    private static IEnumerable<Wait> StartsNotWithout(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        m.Game.Config.AdultContent = false;
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        e.Check($"with adult content off she is asked whatever yes there is, and has no tick (\"{m.Toast?.Title}\")", e.Came && m.Toast is { Title: "Play together", Tick: null, Left: null });
        m.Press("Decline");
        yield return new Wait(() => a.Words == "Mira said no.", 4.0);

        // And off while one is about to begin.
        var (n, k) = (m, a);
        k.PickPlays(n, PairPlays.Everyday);
        n.Open = true;
        yield return new Wait(() => n.Service.Ready && n.WhyNot(k).Length == 0, 5.0);
        n.Click(AnimHug, k);
        yield return e.Asked(k);
        var starts = k.Toast.SaysStarts($"Mira starts {AnimHug}");
        yield return Evening.For(1.0);
        k.Game.Config.AdultContent = false;
        yield return new Wait(() => k.Toast is { Title: "Play together" }, 1.0);
        yield return Evening.For(3.0);
        e.Check($"off while one is about to begin: it is asked instead (\"{k.Toast?.Title}\")", starts && e.Came | (k.Toast is { Title: "Play together", Tick: null }) && !k.EverLaid && !n.EverLaid);
    }

    private static IEnumerable<Wait> StartsNotBusy(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        yield return e.Meet();
        m.Game.UiHidden = true;
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        e.Check($"with the game's windows hidden she could not see it come, so it is a question (\"{m.Toast?.Title}\")", e.Came && m.Toast is { Title: "Play together", Left: null });
        a.Stop();
        yield return new Wait(() => m.Toast == null, 4.0);
        m.Game.UiHidden = false;
        yield return Evening.For(1.0);

        // Something else begins in the three seconds: she plays one of her own.
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast.SaysStarts($"Aria starts {AnimHug}"), 9.0);
        var starts = e.Came;
        yield return Evening.For(0.5);
        m.Game.GPosing = true;
        yield return new Wait(() => m.Toast is { Title: "Play together" }, 1.0);
        var asked = e.Came;
        yield return Evening.For(3.5);
        e.Check("group pose in the three seconds makes it a question, and nothing begins", starts && asked && !m.EverLaid && !a.EverLaid && m.Toast is { Title: "Play together" });
        m.Game.GPosing = false;
        m.Press("Accept");
        yield return e.BothPlay();
        e.Check("which she can say yes to", e.Came);
    }

    private static IEnumerable<Wait> StartsNeverAtAll(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Never);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return new Wait(() => a.Words == "Mira cannot play that right now.", 6.0);
        e.Check($"never: he is told what an Entwine says that cannot play it (\"{a.Words}\"), and she is told nothing ({m.Questions})", e.Came && m.Questions == 0 && m.Words.Length == 0 && !m.EverLaid);
        m.Open = true;
        yield return new Wait(() => m.Service.Ready && m.WhyNot(a).Length == 0, 5.0);
        m.Click(AnimHug, a);
        yield return e.Asked(a);
        var asked = e.Came;
        a.Press("Accept");
        yield return e.BothPlay();
        e.Check("she can still ask him", asked && e.Came && m.Questions == 0);
        a.Click(AnimBench, m);
        yield return new Wait(() => a.Words == "Mira cannot play that right now.", 9.0);
        e.Check("and his next one takes the place of nothing", e.Came && a.Playing && m.Playing && m.Words.StartsWith(AnimHug, StringComparison.Ordinal) && m.Questions == 0);
    }

    private static IEnumerable<Wait> NothingAdult(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        m.Pick(a, rule => rule.Close = PairClose.Everyday);
        m.Open = true;
        yield return e.Meet();
        yield return new Wait(() => m.Service.Ready && m.WhyNot(a).Length == 0, 5.0);
        a.Click(AnimJoined, m);
        yield return new Wait(() => a.Words == "Mira cannot play that right now.", 6.0);
        e.Check($"his one for adults is refused without a word to her (\"{a.Words}\")", e.Came && m.Questions == 0);
        var (not, may) = (string.Empty, "?");
        m.With(() =>
        {
            m.Service.Pick(m.PersonOf(a));
            (not, may) = (m.Service.WhyNot(m.Tile(AnimJoined)), m.Service.WhyNot(m.Tile(AnimHug)));
        });
        m.Click(AnimJoined, a);
        yield return Evening.For(1.0);
        e.Check($"and hers says why she can't ask for it (\"{not}\"), where an everyday one can be (\"{may}\")", not == "Nothing 18+ with Aria." && may.Length == 0 && a.Questions == 0 && m.Service.State == AnimState.Nothing);
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast.SaysStarts($"Aria starts {AnimHug}"), 9.0);
        var starts = e.Came;
        yield return e.BothPlay();
        e.Check("his everyday ones just start", starts && e.Came);
        m.Stop();
        yield return e.AllHome();

        // Picked while one for adults plays: over at once, as with adult content off.
        m.Pick(a, rule => rule.Close = PairClose.All);
        yield return Evening.For(1.0);
        m.Click(AnimJoined, a);
        yield return new Wait(() => a.Toast != null, 9.0);
        a.Press("Accept");
        yield return e.BothPlay();
        var plays = e.Came;
        yield return Evening.For(0.5);
        m.Pick(a, rule => rule.Close = PairClose.Friends);
        yield return e.AllHome();
        e.Check($"picked while one plays it is over at once, for both, and she reads why (\"{m.Words}\", \"{a.Words}\")", plays && e.Came && m.Words == "Nothing 18+ with Aria.");
    }

    /// <summary> A pause ends the round and what plays with one press, and that is no Stop. </summary>
    private static IEnumerable<Wait> StartsPausedInARound(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Always);
        yield return e.Meet();
        foreach (var wait in e.Begin(m, a, AnimJoined))
            yield return wait;
        var plays = e.Came;
        yield return new Wait(() => m.Game.Plugin.Intimate.State is { Active: true, Solo: false }, 8.0);
        plays &= e.Came;
        yield return Evening.For(1.0);
        m.With(() => m.Game.Pairing.Pause(m.Game.Identity, a.Game.Identity, null));
        yield return new Wait(() => m.Home && a.Home && a.Service.State == AnimState.Nothing && !m.Game.Plugin.Intimate.State.Active, 8.0);
        var over = e.Came;
        m.With(() => m.Game.Pairing.Resume(m.Game.Identity, a.Game.Identity));
        yield return new Wait(() => a.Service.State == AnimState.Nothing && a.WhyNot(m).Length == 0 && m.WhyNot(a).Length == 0, 20.0);
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast is { Load: null }, 9.0);
        e.Check($"resumed right after, his next one just starts (\"{m.Toast?.Title}\", {plays}, {over}, {m.LinkTo(a).AsksAgain})", plays && over && m.Toast.SaysStarts($"Aria starts {AnimHug}") && !m.LinkTo(a).AsksAgain);
    }

    private static IEnumerable<Wait> StartsPaused(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.PickPlays(a, PairPlays.Everyday);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        yield return Evening.For(1.0);
        m.With(() => m.Game.Pairing.Pause(m.Game.Identity, a.Game.Identity, null));
        yield return new Wait(() => m.Toast == null, 2.0);
        var gone = e.Came;
        yield return Evening.For(4.0);
        e.Check("paused while one is about to begin: it is gone, and nothing begins", gone && !m.EverLaid && !a.EverLaid);
        m.With(() => m.Game.Pairing.Resume(m.Game.Identity, a.Game.Identity));
        yield return new Wait(() => a.Service.State == AnimState.Nothing && a.WhyNot(m).Length == 0 && m.WhyNot(a).Length == 0, 20.0);
        a.Click(AnimHug, m);
        yield return new Wait(() => m.Toast.SaysStarts($"Aria starts {AnimHug}"), 9.0);
        var starts = e.Came;
        yield return e.BothPlay();
        var plays = e.Came;
        m.With(() => m.Game.Pairing.Pause(m.Game.Identity, a.Game.Identity, TimeSpan.FromHours(1)));
        yield return new Wait(() => m.Home && a.Home && a.Service.State == AnimState.Nothing, 8.0);
        e.Check($"resumed it is as it was, and a pause that ends one takes no yes back ({m.LinkTo(a).Yes}, {m.LinkTo(a).AsksAgain})", starts && plays && e.Came && m.LinkTo(a) is { Yes: PairPlays.Everyday, AsksAgain: false });
    }
}
