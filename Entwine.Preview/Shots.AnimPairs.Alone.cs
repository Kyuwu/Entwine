using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;
using Entwine.Pairing;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> Animations for the user alone while a pair is picked, or while something goes on with one: they see nothing of it, are asked nothing and are told nothing. </summary>
internal static partial class Shots
{
    private static void PairAlone(string root)
    {
        root = AloneMods(root, "alone");
        PairScene Scene(bool told = false)
        {
            var scene = new PairScene(root, told: told);
            AddAlone(LibraryOf(scene.Service), root);
            _ = scene.Service.Tiles;
            return scene;
        }

        void Click(PairScene scene, string name)
        {
            scene.Service.Play(scene.Tile(name));
            scene.On.Until(() => scene.On.Playing == name && scene.Aria.Editor.Laid, 600);
            scene.Run(1f);
        }

        using (var scene = Scene())
        {
            // She is out of reach in every way, and that has no say in it.
            scene.Service.Pick(scene.Person);
            scene.Pairs.Not[MiraIs] = "Needs a newer Entwine.";
            scene.MiraAt += new Vector3(7f, 0f, 0f);
            scene.Run(0.2f);
            var (two, one, notes) = (scene.Service.WhyNot(scene.Tile(AnimHug)), scene.Service.WhyNot(scene.Tile(AloneShuffle)), (scene.Service.Note(scene.Tile(AloneShuffle)), scene.Service.Note(scene.Tile(AnimHug))));
            var untouched = scene.Mira.Editor.Laid;
            Click(scene, AloneShuffle);
            for (var k = 0; k < 60; k++)
            {
                scene.On.Frame();
                untouched |= scene.Mira.Editor.Laid || scene.On.Lina.Editor.Laid;
            }

            AnimCheck($"with a pair picked one for the user alone can be played whatever keeps her from one for two (\"{two}\", \"{one}\"), and says what she sees of it (\"{notes.Item1}\", \"{notes.Item2}\")",
                two.Length > 0 && one.Length == 0 && notes == ("Only you see it.", string.Empty));
            AnimCheck($"it plays on the user only, at once (\"{scene.Service.Words}\"), she stays picked, and nothing at all is said to her ({scene.Pairs.Did.Count} things done, {scene.Pairs.Sent.Count} sent, {scene.Pairs.Said} times told where it is)",
                MathF.Abs(scene.On.OffSpot(scene.Aria).Z - 0.10f) < 0.04f && !untouched && scene.Service is { State: AnimState.Playing, Words: AloneShuffle } && scene.Service.With.Pair == MiraIs && scene.Pairs is { Did.Count: 0, Sent.Count: 0, Said: 0 });

            // Then one for two: she is asked, and the user stands and waits as with any question.
            scene.Pairs.Not.Clear();
            scene.MiraAt -= new Vector3(7f, 0f, 0f);
            scene.Run(0.2f);
            var asked = scene.Ask(AnimHug);
            scene.Run(1f);
            AnimCheck("one for two after that ends it and asks her", asked && scene.Home && scene.Pairs.Did.SequenceEqual(["ask"]) && scene.Service is { State: AnimState.Waiting, Now.Name: AnimHug });

            // And one alone while she thinks about it.
            Click(scene, AloneMind);
            AnimCheck($"clicked while she is asked it takes the question back ({string.Join(", ", scene.Pairs.Did)})", scene.Pairs.Did.SequenceEqual(["ask", "take back"]) && !scene.Pairs.Asking && scene.On.Playing == AloneMind && !scene.Mira.Editor.Laid);
        }

        foreach (var told in new[] { false, true })
        {
            using var scene = Scene(told);
            if (told && scene.Asked(PairParcel("Soft Hug")))
                scene.Press("Accept");
            var plays = told ? scene.Begins() : scene.Plays(AnimHug);
            scene.Run(1f);
            var most = scene.Snaps(() => Click(scene, AloneShuffle));
            scene.Run(2f);
            var (said, off) = (scene.Pairs.Said, scene.On.OffSpot(scene.Aria));
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"clicked while {(told ? "she has the user at her spot" : "she is at the user's")}: that ends first, she is told so and is as the game has her, and the user dances on their own spot (hips {off.Z:F3} m before it; {most * 1000f:F0} mm in a frame at the most)"),
                plays && scene.Pairs.Did[^1] == "stop" && scene.Pairs.Said == said && scene.Mira.Character.PoseIsUntouched(out _) && MathF.Abs(MathF.Abs(off.Z) - 0.10f) < 0.04f && Vector3.Distance(scene.Aria.Character.WorldNow("n_root"), scene.On.At) < 1e-4f && scene.On.Playing == AloneShuffle && most < 0.25f);
            AnimCheck($"nobody dances along who was not picked at the click (\"{scene.Service.With.Name}\" is now)", scene.On.Lina.Character.PoseIsUntouched(out _) && scene.On.Game.Companions.StayNow.Length == 0);
        }

        using (var scene = Scene(told: true))
        {
            // She asks in the middle of a dance.
            Click(scene, AloneTwirl);
            var up = scene.Asked(PairParcel("Soft Hug"));
            scene.Run(1f);
            var goesOn = scene.On.Playing == AloneTwirl;
            scene.Press("Accept");
            var plays = scene.Begins();
            scene.Run(1f);
            AnimCheck("asked by a pair while dancing: that goes on until the yes, and then the two play", up && goesOn && plays && MathF.Abs(scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw).Z - 0.15f) < 0.04f && scene.On.Lina.Character.PoseIsUntouched(out _));
        }
    }

    /// <summary> Two whole plugins with a mailbox between them: whatever the one dances alone, not a byte in it is another one than before, and the other one's screen shows nothing. </summary>
    private static IEnumerable<Wait> ForOneAlone(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);

        // Kept to himself by the switch above the animations.
        a.Game.Config.PairsSeeSolo = false;
        yield return e.Meet();
        AddAlone(LibraryOf(a.Service), AloneRoot(a));
        yield return Evening.For(0.5);
        var (puts, live, before) = (e.Box.Puts, e.Box.LivePuts, Boxes(e.Box));
        foreach (var name in new[] { AloneShuffle, AloneMind })
        {
            a.Click(name, m);
            yield return new Wait(() => a.Own.Editor.Laid && a.Service is { State: AnimState.Playing } && a.Words == name, 6.0);
            e.Check($"\"{name}\" plays at once with her picked (\"{a.Words}\", with {a.Service.With.Name})", e.Came && a.Service.With.Pair == m.Game.Identity);
            yield return Evening.For(2.0);
            e.Check("she stands as ever on both screens", !m.EverLaid && !a.Partner.Editor.Laid && m.Service.State == AnimState.Nothing && m.Questions == 0);
        }

        a.Stop();
        yield return e.AllHome();
        e.Check($"nothing was put in the mailbox for any of it ({e.Box.Puts - puts} boxes, {e.Box.LivePuts - live} of what goes on), and every byte that lies there is as it was ({before.Length})", e.Came && e.Box.Puts == puts && e.Box.LivePuts == live && Boxes(e.Box).SequenceEqual(before));
    }

    /// <summary> Each sees what the other plays alone, on that one's body, at the same moment of it; and it is over with it, with a step, with the switch, and for adults with adult content off. </summary>
    private static IEnumerable<Wait> TheySeeIt(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();

        // The tab is open at both, so each has looked through its mods.
        foreach (var c in e.Computers)
            c.Open = true;
        yield return new Wait(() => e.Computers.TrueForAll(c => LibraryOf(c.Service) is { Ready: true, Complete: true, Tiles.Count: > 0 }), 20.0);
        foreach (var c in e.Computers)
            AddAlone(LibraryOf(c.Service), AloneRoot(c));
        yield return Evening.For(0.5);

        // How far the two screens have somebody's hips, hands and head apart.
        static float Off(Body here, Body there) => new[] { "j_kosi", "j_te_l", "j_te_r", "j_kao" }.Max(bone => Vector3.Distance(here.Character.WorldNow(bone), there.Character.WorldNow(bone)));

        a.Click(AloneShuffle, m);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        e.Check($"she sees him dance, and nobody was asked anything ({m.Questions} questions)", e.Came && m.Questions == 0 && a.Playing && m.Service.State == AnimState.Nothing);
        yield return Evening.For(4.0);
        var off = Off(a.Own, m.Partner);
        e.Check($"on both screens he is as far in it ({off * 1000f:F0} mm apart), and she stands as ever", off < 0.03f && !m.Own.Editor.Laid && !a.Partner.Editor.Laid);
        e.Check($"the tab says that it is seen (\"{a.Service.ShareNote}\")", a.Service.ShareNote == "Your pairs near you see it.");

        m.Click(AloneTwirl, a);
        yield return new Wait(() => a.Partner.Editor.Laid || m.Service.State != AnimState.Playing, 12.0);
        var both = a.Partner.Editor.Laid && m.Partner.Editor.Laid && a.Own.Editor.Laid;
        e.Check($"she dances as well: each sees the other, and goes on with their own (\"{a.Words}\", \"{m.Words}\")", both || m.Service.WhyNot(m.Tile(AloneTwirl)).Length > 0);

        // The switch, in the middle of it.
        a.With(() => a.Game.Config.PairsSeeSolo = false);
        yield return new Wait(() => !m.Partner.Editor.Laid, 8.0);
        e.Check("switched off in the middle he goes on, and she no longer sees it", e.Came && a.Playing);
        a.With(() => a.Game.Config.PairsSeeSolo = true);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        e.Check("and on again she does", e.Came);

        // One for adults: only while she has adult content on, at once.
        m.Stop();
        a.Click(AloneLate, m);
        yield return new Wait(() => m.Log.Exists(line => line.Contains("plays one for adults alone", StringComparison.Ordinal)) && m.Partner.Editor.Laid, 14.0);
        e.Check("one for adults shows while she has adult content on too", e.Came);
        m.With(() => m.Game.Config.AdultContent = false);
        yield return new Wait(() => !m.Partner.Editor.Laid, 0.6);
        e.Check("and is gone at once when she switches that off", e.Came && a.Playing);
        m.With(() => m.Game.Config.AdultContent = true);
        a.Stop();
        yield return new Wait(() => !m.Partner.Editor.Laid, 8.0);
        m.With(() => m.Game.Config.AdultContent = false);
        m.Log.Clear();
        a.Click(AloneLate, m);
        yield return Evening.For(6.0);
        e.Check("with it off from the start she never sees any of it", !m.Partner.Editor.Laid && a.Playing && m.Log.Exists(line => line.Contains("it is for adults, and adult content is off", StringComparison.Ordinal)));

        a.Click(AloneShuffle, m);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        var again = e.Came;
        a.Walks(0.6f);
        yield return new Wait(() => !m.Partner.Editor.Laid && !a.Own.Editor.Laid, 6.0);
        e.Check("a step of his ends it on both screens", again && e.Came);
        yield return e.AllHome();
        yield return Evening.For(6.0);
        e.Check("over, both are as the game has them, and nothing of it lies in the mailbox", Lying(a, m) == 0 && Lying(m, a) == 0 && !a.PlaceWritten && !m.PlaceWritten);

        int Lying(Computer of, Computer to)
        {
            var secret = of.Game.Config.Links!.First(l => l.Identity == to.Game.Identity).SecretBytes()!;
            return Enumerable.Range(AnimParcel.MostBoxes, LoneParcel.MostBoxes).Sum(i => e.Box.Peek(MailKind.Box, PairCrypto.AnimAddress(secret, of.Game.Identity, i)) is { } lies ? lies.Length - 29 : 0);
        }
    }

    /// <summary> What never comes of it: on a body that takes no part, beside an animation for the two of them, and with pairing switched off. </summary>
    private static IEnumerable<Wait> NeverSeen(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        AddAlone(LibraryOf(a.Service), AloneRoot(a));
        yield return Evening.For(0.5);

        // An Entwine that was changed could send one while its user is somebody who takes no part.
        var race = m.Partner.Member.Runtime.Race;
        m.Partner.Member.Runtime.Race = 1101;
        a.Click(AloneShuffle, m);
        var ever = false;
        m.Seen = () => ever |= m.Partner.Editor.Laid;
        yield return Evening.For(6.0);
        e.Check($"nothing is laid on a body that takes no part, whatever is sent for it (\"{a.Service.ShareNote}\")", !ever && a.Playing && a.Service.ShareNote.Length > 0);
        (m.Seen, m.Partner.Member.Runtime.Race) = (null, race);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        var asked0 = (System.Collections.IDictionary)typeof(AnimService).GetField("bodyFiles", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(m.Service)!;
        e.Check("and it is once that body takes part, though she never opened the Animations tab: the bones of that body were asked for", e.Came && asked0.Count > 0);

        // One for the two of them takes the place of it.
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        var asked = e.Came;
        m.Press("Accept");
        yield return e.BothPlay();
        yield return Evening.For(2.0);
        e.Check($"one for two takes over from it on both screens ({e.Differ() * 1000f:F0} mm apart)", asked && a.Playing && m.Playing && e.Differ() < 0.03f && a.Service.ShareNote.Length == 0);
        a.Stop();
        yield return e.AllHome();
        e.Check("and after it nobody still dances", e.Came && !m.Partner.Editor.Laid && !a.Own.Editor.Laid);

        a.Click(AloneShuffle, m);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        var again = e.Came;
        m.With(() => m.Game.Config.Enabled = false);
        yield return new Wait(() => m.Partner.Character.PoseIsUntouched(out _), 1.5);
        e.Check("with her Entwine off it is gone, and he goes on", again && e.Came && a.Playing);
        m.With(() => m.Game.Config.Enabled = true);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        again = e.Came;
        m.With(() => m.Game.Config.PairingEnabled = false);
        yield return new Wait(() => !m.Partner.Editor.Laid, 12.0);
        e.Check("with her pairing off she sees nothing of it, and he goes on", again && e.Came && a.Playing);
        a.Stop();
        yield return e.AllHome();
        e.Check("nobody's place was ever written", !a.PlaceWritten && !m.PlaceWritten);
    }

    /// <summary> One of Entwine's own, which nobody has in a file: only there with Developer tools on, and played with a pair who has them off like any other. </summary>
    private static IEnumerable<Wait> EntwinesOwn(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        foreach (var c in e.Computers)
            c.Open = true;
        yield return new Wait(() => e.Computers.TrueForAll(c => LibraryOf(c.Service) is { Ready: true, Complete: true, Tiles.Count: > 0 }), 20.0);
        yield return Evening.For(0.3);
        var none = !a.Service.Tiles.Any(OwnAnims.Is);
        a.Game.Config.DeveloperTools = true;
        yield return new Wait(() => a.Service.Tiles.Any(OwnAnims.Is), 3.0);
        e.Check($"Entwine's own are there with Developer tools on and not without ({none}, {a.Service.Tiles.Count(OwnAnims.Is)})", none && e.Came && a.Service.Tiles.Count(OwnAnims.Is) == OwnAnims.Tiles.Count && !m.Service.Tiles.Any(OwnAnims.Is));

        a.Click("Slow dance", m);
        yield return e.Asked(m);
        var asked = e.Came;
        m.Press("Accept");
        yield return e.BothPlay();
        yield return Evening.For(3.0);
        e.Check($"one of them plays with a pair, on both screens alike ({e.Differ() * 1000f:F0} mm apart)", asked && a.Playing && m.Playing && e.Differ() < 0.03f && a.Words.StartsWith("Slow dance", StringComparison.Ordinal));
        a.Stop();
        yield return e.AllHome();

        a.Click("Twirl", m);
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        e.Check("and one for the user alone is seen by her", e.Came && a.Playing && m.Service.State == AnimState.Nothing);

        // What it was judged and fitted as is kept when they begin the same one anew; and its sounds were looked for in her mods, so they go with adult content.
        const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var lone = ((System.Collections.IDictionary)typeof(AnimService).GetField("lones", any)!.GetValue(m.Service)!).Values.Cast<object>().Single();
        object? Of(string field) => lone.GetType().GetField(field, any)!.GetValue(lone);
        var (fitted, busy, mods) = (Of("Fitted"), Of("Busy"), (bool)Of("ShowsMods")!);
        m.With(() =>
        {
            var heard = (LoneHeard)Of("Heard")!;
            lone.GetType().GetMethod("Hears", any)!.Invoke(lone, [heard with { Number = (ushort)(heard.Number + 1) }]);
        });
        var again = !(bool)Of("Began")! && ReferenceEquals(Of("Fitted"), fitted);
        yield return new Wait(() => (bool)Of("Began")!, 3.0);
        e.Check("the same one begun again is not judged and fitted again", fitted != null && again && e.Came && ReferenceEquals(Of("Fitted"), fitted) && ReferenceEquals(Of("Busy"), busy));
        m.With(() => m.Game.Config.AdultContent = false);
        yield return Evening.For(1.0);
        var silent = (bool)Of("ShowsMods")! && (bool)Of("Began")!;
        m.With(() => m.Game.Config.AdultContent = true);
        e.Check($"with adult content switched off meanwhile an everyday one goes on, and stays known as one whose sounds may be out of her mods ({mods}, {silent})", mods && silent);
        a.Stop();
        yield return e.AllHome();
        a.Game.Config.DeveloperTools = false;
        yield return new Wait(() => !a.Service.Tiles.Any(OwnAnims.Is), 3.0);
        e.Check("off again they are gone, and both are as the game has them", e.Came && !a.PlaceWritten && !m.PlaceWritten);
    }

    /// <summary> Everything that lies in a mailbox, to the byte. </summary>
    private static string[] Boxes(MemoryMailbox box)
    {
        var all = (Dictionary<string, (byte[] Data, string Owner, int Version)>)typeof(MemoryMailbox).GetField("boxes", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(box)!;
        lock (typeof(MemoryMailbox).GetField("gate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(box)!)
            return [.. all.Select(one => $"{one.Key} {one.Value.Version} {Convert.ToHexString(one.Value.Data)}").Order(StringComparer.Ordinal)];
    }

    private static string AloneRoot(Computer screen) => System.IO.Path.GetDirectoryName(screen.Service.ModsFolder()!)!;
}
