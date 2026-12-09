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

// The socket picked in intimate mode's menu between two whole plugins: Mira bent over in front of Aria on both screens,
// with both openings in reach of Aria's plug. Aria's menu has the row, Mira's only the name of the one in use. Aria
// picks; on her screen her plug goes over, and on Mira's screen, once the mailbox has carried the pick, Mira's plugin
// moves Aria's plug the same way. Part of the "intimate" checks.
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

        // Mira bent over in front of Aria on both screens, her two openings 4 cm in front of the plug's base.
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
        Check("sockets, two plugins: Mira bent over in front of Aria: the mode is on on both, the plug in the vagina on both screens; Aria's menu has the row, Mira's names the vagina",
            ready && began && In(two.AriaHers, two.AriaMira, PartTemplates.Vagina) && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina)
            && a is { ShowSockets: true, SocketIn: 0, MayPickSocket: true } && m is { ShowSockets: false, SocketUsed: "Vagina", MayPickSocket: false });

        // The two menus side by side.
        var screen = new Screen(744, 446, fonts);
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

        // Aria presses the anus on her menu, as the window does.
        var logged = 0;
        void Hear(string line) => logged += line.Contains("intimate menu: Anus picked", StringComparison.Ordinal) ? 1 : 0;
        FileLog.Heard += Hear;
        a.PickSocket?.Invoke(1);
        FileLog.Heard -= Hear;
        var watch = Stopwatch.StartNew();
        var herScreen = two.Until(() => In(two.AriaHers, two.AriaMira, PartTemplates.Anus), 4000) ? watch.ElapsedMilliseconds : -1;
        var miraScreen = two.Until(() => In(two.MiraAria, two.MiraHers, PartTemplates.Anus), 4000) ? watch.ElapsedMilliseconds : -1;
        two.Until(() => m.SocketUsed == "Anus" && a.SocketIn == 1, 2000);
        two.Live(600);
        Check($"sockets, two plugins: Aria picks the anus: on her screen her plug is in it {herScreen} ms later, and on Mira's screen too, {miraScreen} ms later; Mira's menu names it, and the log says so",
            herScreen is > 900 and < 2500 && miraScreen is > 900 and < 3500 && a is { SocketPicked: 1, SocketIn: 1 } && m.SocketUsed == "Anus"
            && logged == 1 && In(two.AriaHers, two.AriaMira, PartTemplates.Anus) && In(two.MiraAria, two.MiraHers, PartTemplates.Anus));
        Picture("intimate-pair-sockets-2-anus");

        // Mira cannot pick: her menu has no row, and the view's press does nothing.
        m.PickSocket?.Invoke(0);
        two.Live(1500);
        Check("sockets, two plugins: a press on Mira's side does nothing: still in the anus on both screens",
            In(two.AriaHers, two.AriaMira, PartTemplates.Anus) && In(two.MiraAria, two.MiraHers, PartTemplates.Anus) && theirs.State.Socket.Pick == SocketPick.Anus);

        // Adult content off on Aria's side: the mode ends there, and no body keeps the pick.
        aria.Config.AdultContent = false;
        two.Live(1500);
        Check("sockets, two plugins: adult content off on Aria's side: the menu and the pick are gone there, and no body on her screen is handed it",
            !a.Active && !a.ShowSockets && aria.Bodies.All(body => body.Member.Runtime.Pick == SocketPick.None && body.Member.Runtime.PickIn == null));
        aria.Config.AdultContent = true;
    }

    /// <summary>
    /// A live box as Entwine 0.20.1.1 writes it, from one of this build: intimate mode's record without the knows bits,
    /// the Sync press and the socket picked; no line-up or press records; nothing in the box's last three bytes.
    /// </summary>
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

    /// <summary>
    /// Socket choice with a partner on Entwine 0.20.1.1, before picks: Mira's plugin stands in for one, its boxes as that
    /// version writes them and Aria's as it reads them (frozen in the mailbox). The pace is shared, a pick is not: Aria's
    /// menu says so under the row, and on Mira's screen the plug stays where it was.
    /// </summary>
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

            // Mira's box as 0.20.1.1 writes it, and Aria's as 0.20.1.1 reads it: the same, as it skips what it does not know.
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
        Check($"sockets, a partner on 0.20.1.1: the pace is shared ({a.InStep}, {m.InStep}); Aria's menu has the row and says under it \"{IntimateWindow.SocketsHereOnlyWords}\" ({a.SocketsHereOnly}); Mira's says nothing of it",
            ready && began && a is { ShowSockets: true, SocketsHereOnly: true, MayPickSocket: true } && !m.SocketsHereOnly && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina));

        // Aria picks the anus: on her screen her plug goes over; Mira's screen, as 0.20.1.1, keeps it where it was.
        a.PickSocket?.Invoke(1);
        var herScreen = two.Until(() => In(two.AriaHers, two.AriaMira, PartTemplates.Anus), 4000);
        two.Live(2500);
        Check("sockets, a partner on 0.20.1.1: Aria picks the anus: her plug goes over on her screen, on Mira's it stays in the vagina, and Aria's menu still says it is only on her screen",
            herScreen && In(two.MiraAria, two.MiraHers, PartTemplates.Vagina) && mira.Plugin.Intimate.State.Socket.Pick == SocketPick.None && a.SocketsHereOnly && a.InStep);

        var screen = new Screen(380, 476, fonts);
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
