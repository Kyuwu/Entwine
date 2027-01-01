using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> Bends a body forward at the hips by this many degrees, its legs left standing, as on all fours. </summary>
    private static void BendOver(FakeCharacter body, float degrees)
    {
        var pivot = body.Rest("j_kosi").Pos;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * MathF.PI / 180f);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name is "n_root" || bone.Name.StartsWith("j_asi_", StringComparison.Ordinal))
                    continue;

                bone.Pos = pivot + Vector3.Transform(bone.Pos - pivot, turn);
                bone.Rot = Quaternion.Normalize(turn * bone.Rot);
            }
        }

        body.ResetPose();
    }

    private static void IntimateSocketsScenario(string output, string fonts)
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (hers, theirs) = (aria.Plugin.Intimate, mira.Plugin.Intimate);
        var (a, m) = (hers.View, theirs.View);

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000) && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried;
        two.Live(600);

        foreach (var body in new[] { two.AriaMira, two.MiraHers })
        {
            BendOver(body.Character, 80f);
            body.Character.Place(new Vector3(0f, -0.044f, 0.18f), 0f, 1f);
        }

        bool In(Body plugBody, Body socketBody, string template)
            => plugBody.Member.Runtime.Plugs.FirstOrDefault() is { Target: { } target } plug && ReferenceEquals(target.Owner, socketBody.Member.Runtime)
               && target.Setup.Template == template && plug.Weight > 0.9f;

        var began = two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);
        two.Live(800);
        Check($"sockets, two plugins: Mira bent over in front of Aria: the mode is on on both, the plug in the vagina on both screens; both menus have the row with the vagina lit, both in reach on Mira's screen too; the role lines say who gives (\"{a.RoleLine}\", \"{m.RoleLine}\")",
            ready && began && In(two.AriaHers, two.AriaMira, PartTemplates.Vagina) && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina)
            && a is { ShowSockets: true, SocketIn: 0, MayPickSocket: true } && m is { ShowSockets: true, SocketIn: 0, SocketUsed: "Vagina", MayPickSocket: true }
            && m.SocketReach[0] && m.SocketReach[1] && a.RoleLine == "Giver: you · Receiver: Mira" && m.RoleLine == "Giver: Aria · Receiver: you");

        var screen = new Screen(744, 476, fonts);
        var menus = new[]
        {
            new IntimateWindow(a, () => true) { WindowName = "Entwine intimate###sockets-aria" },
            new IntimateWindow(m, () => true) { WindowName = "Entwine intimate###sockets-mira" },
        };

        void Picture(string name)
        {
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return IconFontPop.Instance;
            };
            Theme.Snap(Palette.Intimate);
            for (var frame = 0; frame < 30; frame++)
            {
                screen.Frame(() =>
                {
                    var list = ImGui.GetBackgroundDrawList();
                    list.AddText(new Vector2(26, 16), 0xFFFFFFFF, "Aria's screen: her plug is in");
                    list.AddText(new Vector2(394, 16), 0xFFFFFFFF, "Mira's screen");
                    for (var i = 0; i < menus.Length; i++)
                    {
                        var window = menus[i];
                        if (!window.DrawConditions())
                            continue;

                        window.PreDraw();
                        ImGui.SetNextWindowPos(new Vector2(24 + i * 368, 44));
                        ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                        window.Draw();
                        ImGui.End();
                        window.PostDraw();
                    }
                });
            }

            var file = Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
            Theme.Snap(Palette.Entwine);
        }

        Picture("intimate-pair-sockets-1-vagina");

        var logged = 0;
        void Hear(string line) => logged += line.Contains("intimate menu: Anus picked", StringComparison.Ordinal) ? 1 : 0;
        FileLog.Heard += Hear;
        a.PickSocket?.Invoke(1);
        FileLog.Heard -= Hear;
        var watch = Stopwatch.StartNew();
        var miraTold = false;

        // Both screens are watched from a pick on: whether the plug glides from the one opening into the other there, its least strength, and when it is over in it.
        var screens = new[] { (Plug: two.AriaHers, Socket: two.AriaMira), (Plug: two.MiraAria, Socket: two.MiraHers) };
        var (glided, least, over) = (new bool[2], new[] { 1f, 1f }, new long[] { -1, -1 });
        bool BothOver(string from, string to)
        {
            miraTold |= m.SocketNote == "Aria picked anus.";
            for (var i = 0; i < screens.Length; i++)
            {
                if (screens[i].Plug.Member.Runtime.Plugs.FirstOrDefault() is not { } plug)
                    continue;

                least[i] = MathF.Min(least[i], plug.Weight);
                glided[i] |= plug.SwapFrom?.Setup.Template == from && plug.Target?.Setup.Template == to;
                if (over[i] < 0 && plug.SwapFrom == null && In(screens[i].Plug, screens[i].Socket, to))
                    over[i] = watch.ElapsedMilliseconds;
            }

            return over[0] >= 0 && over[1] >= 0;
        }

        two.Until(() => BothOver(PartTemplates.Vagina, PartTemplates.Anus), 6000);
        two.Until(() => m.SocketUsed == "Anus" && a.SocketIn == 1, 2000);
        two.Live(600);
        Check($"sockets, two plugins: Aria picks the anus: her plug glides into it ({glided[0]}) and is over {over[0]} ms later, and on Mira's screen too ({glided[1]}), {over[1]} ms later, its strength never under {least[0]:F2} and {least[1]:F2}; Mira's menu lights it and said \"Aria picked anus.\" ({miraTold}), and the log says so",
            glided[0] && glided[1] && least[0] > 0.9f && least[1] > 0.9f && over[0] is > 0 and < 2500 && over[1] is > 0 and < 3500 && a is { SocketPicked: 1, SocketIn: 1 } && m is { SocketUsed: "Anus", SocketPicked: 1 } && miraTold
            && logged == 1 && In(two.AriaHers, two.AriaMira, PartTemplates.Anus) && In(two.MiraAria, two.MiraHers, PartTemplates.Anus));
        Picture("intimate-pair-sockets-2-anus");

        var ariaTold = false;
        (glided, least, over) = (new bool[2], new[] { 1f, 1f }, new long[] { -1, -1 });
        watch.Restart();
        m.PickSocket?.Invoke(0);
        two.Until(() =>
        {
            ariaTold |= a.SocketNote == "Mira picked vagina.";
            return BothOver(PartTemplates.Anus, PartTemplates.Vagina);
        }, 6000);
        var (backThere, backHere) = (over[0], over[1]);
        two.Live(400);
        Check($"sockets, two plugins: Mira, the one entered, picks the vagina: on her screen Aria's plug glides back into it ({glided[1]}) and is over {backHere} ms later, on Aria's ({glided[0]}) {backThere} ms later, its strength never under {least[1]:F2} and {least[0]:F2}; Aria's menu said \"Mira picked vagina.\" ({ariaTold}), and both have the same pick",
            glided[0] && glided[1] && least[0] > 0.9f && least[1] > 0.9f && backHere is > 0 and < 3500 && backThere is > 0 and < 3500 && ariaTold && In(two.AriaHers, two.AriaMira, PartTemplates.Vagina) && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina)
            && theirs.State.Socket.Pick == SocketPick.Vagina && hers.State.Socket.Pick == SocketPick.Vagina && theirs.State.Socket.Rev == hers.State.Socket.Rev);
        Picture("intimate-pair-sockets-2b-mira-picks");

        aria.Config.AdultContent = false;
        two.Live(1500);
        Check("sockets, two plugins: adult content off on Aria's side: the menu and the pick are gone there, and no body on her screen is handed it",
            !a.Active && !a.ShowSockets && aria.Bodies.All(body => body.Member.Runtime.Pick == SocketPick.None && body.Member.Runtime.PickIn == null));
        aria.Config.AdultContent = true;
    }

    /// <summary> A live box as Entwine 0.20.1.1 writes it, from one of this build: intimate mode's record without the knows bits, the Sync press and the socket picked. </summary>
    internal static byte[] As0201(byte[] content)
    {
        var old = (byte[])content.Clone();
        var count = old.Length > 16 ? old[16] : 0;
        var kept = 0;
        for (var i = 0; i < count && 17 + (i + 1) * 30 <= old.Length; i++)
        {
            var record = content.AsSpan(17 + i * 30, 30).ToArray();
            if (record[4] is ToolsWire.LineUpKind or ToolsWire.PressKind)
                continue;

            if (record[4] == IntimateWire.Kind)
            {
                record[5] &= 3;
                record.AsSpan(6, 4).Clear();
                record.AsSpan(14, 2).Clear();
                record.AsSpan(23, 4).Clear();
            }

            record.CopyTo(old, 17 + kept++ * 30);
        }

        if (old.Length > 16)
        {
            old[16] = (byte)kept;
            old.AsSpan(17 + kept * 30).Clear();
        }

        return old;
    }

    /// <summary> Socket choice with a partner on Entwine 0.20.1.1, before picks. </summary>
    private static void IntimateSocketsOlderScenario(string output, string fonts)
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (a, m) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        byte[] Secret() => (aria.Config.Links ?? []).FirstOrDefault(l => l.Identity == mira.Identity)?.SecretBytes() ?? [];
        aria.Mailbox.OnRead = (kind, address, data) =>
        {
            var secret = Secret();
            if (kind != MailKind.Live || secret.Length == 0)
                return data;

            foreach (var sender in new[] { mira.Identity, aria.Identity })
            {
                if (PairCrypto.TryOpenLive(secret, sender, address, data, out var plain))
                    return PairCrypto.SealLive(secret, sender, address, As0201(plain));
            }

            return data;
        };

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        two.Live(600);
        foreach (var body in new[] { two.AriaMira, two.MiraHers })
        {
            BendOver(body.Character, 80f);
            body.Character.Place(new Vector3(0f, -0.044f, 0.18f), 0f, 1f);
        }

        bool In(Body plugBody, Body socketBody, string template)
            => plugBody.Member.Runtime.Plugs.FirstOrDefault() is { Target: { } target } plug && ReferenceEquals(target.Owner, socketBody.Member.Runtime)
               && target.Setup.Template == template && plug.Weight > 0.9f;

        var began = two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);
        two.Live(800);
        // Both read the one mailbox, so each screen hears the other as 0.20.1.1.
        Check($"sockets, a partner on 0.20.1.1: the pace is shared ({a.InStep}, {m.InStep}); Aria's menu has the row and says under it \"{IntimateWindow.SocketsHereOnlyWords}\" ({a.SocketsHereOnly}); Mira, the one entered, has the row too and the same line ({m.SocketsHereOnly})",
            ready && began && a is { ShowSockets: true, SocketsHereOnly: true, MayPickSocket: true } && m is { ShowSockets: true, SocketsHereOnly: true, MayPickSocket: true } && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina));

        a.PickSocket?.Invoke(1);
        var herScreen = two.Until(() => In(two.AriaHers, two.AriaMira, PartTemplates.Anus), 4000);
        two.Live(2500);
        Check("sockets, a partner on 0.20.1.1: Aria picks the anus: her plug goes over on her screen, on Mira's it stays in the vagina, and Aria's menu still says it is only on her screen",
            herScreen && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina) && mira.Plugin.Intimate.State.Socket.Pick == SocketPick.None && a.SocketsHereOnly && a.InStep);

        var screen = new Screen(380, 506, fonts);
        var menu = new IntimateWindow(a, () => true) { WindowName = "Entwine intimate###sockets-older" };
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return IconFontPop.Instance;
        };
        Theme.Snap(Palette.Intimate);
        for (var frame = 0; frame < 30; frame++)
        {
            screen.Frame(() =>
            {
                ImGui.GetBackgroundDrawList().AddText(new Vector2(26, 16), 0xFFFFFFFF, "Aria's screen, Mira on Entwine 0.20.1.1");
                menu.PreDraw();
                ImGui.SetNextWindowPos(new Vector2(24, 44));
                ImGui.Begin(menu.WindowName, menu.Flags | ImGuiWindowFlags.NoCollapse);
                menu.Draw();
                ImGui.End();
                menu.PostDraw();
            });
        }

        var file = Path.Combine(output, "intimate-pair-sockets-3-older-partner.png");
        screen.Save(file);
        Console.WriteLine(file);
        Theme.Snap(Palette.Entwine);
    }
}
