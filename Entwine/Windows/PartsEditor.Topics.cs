using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Clothes;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Body tab as a first page with what the character does and a tile for each topic, and the page behind each tile. </summary>
internal sealed partial class PartsEditor
{
    private static readonly Topic[] BodyTopics = [Topic.Parts, Topic.Mouth, Topic.Openings, Topic.Reactions, Topic.Jiggle, Topic.Face, Topic.Clothes];

    /// <summary> The cards of the first page, by which the search opens it. </summary>
    private static readonly string[] BodyHome = ["role"];

    /// <summary> Which page of Body is open. </summary>
    internal TopicPages Pages { get; } = new();

    /// <summary> Goes to a setting on another page or tab, and marks it there; set by the window this is in. </summary>
    internal Action<string, Topic, MainItem>? GoTo { get; set; }

    /// <summary> A character drawn for the Body tab, handed from page to page. </summary>
    private readonly record struct Drawn(CharacterSetup Setup, SceneMember? Member, HashSet<string>? Has, BodyHas Body, bool Mine, string Name, bool Adult);

    /// <summary> The Body tab of one character: the first page, or the page that is open. </summary>
    public void Draw(string name, bool mine)
    {
        var (setup, member, has) = Look(name, mine);
        drawingOwn = mine;
        Seen?.Clear();
        ImGui.PushID(name);
        var body = BodyOf(member, has);
        var it = new Drawn(setup, member, has, body, mine, name, Config.AdultContent && !body.NoAdult);

        if (mine && (GuideMarks.Scrolls("mine-body") || GuideMarks.Scrolls("mine-parts")))
            Pages.Open = Topic.Home;
        var pages = 0;
        Span<Topic> own = stackalloc Topic[BodyTopics.Length];
        foreach (var topic in BodyTopics)
        {
            if (Has(it, topic))
                own[pages++] = topic;
        }

        Pages.Follow(own[..pages], BodyHome);

        // A page this character does not have, such as Mouth after adult content was switched off.
        if (Pages.Open != Topic.Home && !Has(it, Pages.Open))
        {
            Pages.Open = Topic.Home;
            Pages.Jump();
        }

        // The body mod decides which penis shows. One with both always gives with the hard one: the soft one goes in nowhere.
        if (it.Adult && body.BothPenises && PartTemplates.SoftPenis(setup))
        {
            PartTemplates.SetSoftPenis(setup, false);
            Config.Save();
        }

        if (Pages.Shows(Topic.Home))
            DrawHome(it);
        foreach (var topic in BodyTopics)
        {
            if (Pages.Shows(topic) && Has(it, topic))
                DrawTopic(it, topic);
        }

        if (Pages.BeginNext(out var next))
        {
            if (next == Topic.Home)
                DrawHome(it);
            else if (Has(it, next))
                DrawTopic(it, next);
            Pages.EndNext();
        }

        ImGui.PopID();
    }

    /// <summary> Whether a character has a page at all: what is for adults stays away with adult content off, and on a body that takes no part in it. </summary>
    private bool Has(in Drawn it, Topic topic) => topic switch
    {
        Topic.Mouth or Topic.Openings => it.Adult,
        Topic.Reactions => it.Adult || HasSpeed(it),

        // Only whose clothes are the user's to change: their own and their companions'.
        Topic.Clothes => it.Adult && HasSpeed(it),
        _ => true,
    };

    private void DrawTopic(in Drawn it, Topic topic)
    {
        switch (topic)
        {
            case Topic.Parts:
                DrawPartsPage(it);
                break;
            case Topic.Mouth:
                DrawMouthPage(it);
                break;
            case Topic.Openings:
                DrawOpeningsPage(it);
                break;
            case Topic.Reactions:
                DrawReactionsPage(it);
                break;
            case Topic.Jiggle:
                DrawJigglePage(it);
                break;
            case Topic.Face:
                DrawFacePage(it);
                break;
            case Topic.Clothes:
                DrawClothesPage(it);
                break;
        }
    }

    // ---- the first page ----

    private void DrawHome(in Drawn it)
    {
        if (it.Mine && GuideMarks.TakeScroll("mine-body"))
            ImGui.SetScrollY(0f);
        if (Config.AdultContent)
            DrawRoleCard(it.Setup, it.Member, it.Has, it.Body, it.Mine, it.Name);

        var top = ImGui.GetCursorScreenPos();
        var (row, at) = (default(Ui.TileRow), 0);
        var spacing = ImGui.GetStyle().ItemSpacing;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, 6f * S));
        foreach (var topic in BodyTopics)
        {
            if (!Has(it, topic))
                continue;

            if (at % 2 == 0)
                row = Ui.BeginTiles(2, side: true);
            DrawBodyTile(it, topic, row, at % 2);
            if (at++ % 2 == 1)
                Ui.EndTiles(row);
        }

        if (at % 2 == 1)
            Ui.EndTiles(row);
        ImGui.PopStyleVar();
        if (it.Mine)
            GuideMarks.Rect("mine-body", top, new Vector2(ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X, ImGui.GetItemRectMax().Y));

        DrawReset(it.Setup);
        ImGui.SameLine(0f, 6f * S);
        if (Ui.Button(BackUpLabel, FontAwesomeIcon.Wrench, tooltip: "Back up or restore this setup as one line of text: on Help and fixes."))
            plugin.OpenSetupTools(it.Name);
        Seen?.Buttons.Add(BackUpLabel);
    }

    internal const string BackUpLabel = "Back up";

    private void DrawBodyTile(in Drawn it, Topic topic, in Ui.TileRow row, int place)
    {
        var setup = it.Setup;
        bool? on = topic switch
        {
            Topic.Jiggle => it.Adult || !it.Body.NoAdult ? setup.Jiggles : null,
            Topic.Face => setup.Faces,
            Topic.Clothes => setup.Clothes.On,
            _ => null,
        };
        var (words, lit) = StateOf(it, topic);
        var (opens, flips) = Ui.TopicTile(row, place, TopicPages.Icon(topic), NameOf(it, topic), words, lit, Changed(it, topic, ownSwitch: true), on, TipOf(it, topic));
        if (opens)
            Pages.Open = topic;
        if (!flips)
            return;

        if (topic == Topic.Clothes)
        {
            setup.Clothes.On = !setup.Clothes.On;
            plugin.Clothes?.SettingChanged(it.Name);
            return;
        }

        if (topic == Topic.Jiggle)
            setup.Jiggles = !setup.Jiggles;
        else
            setup.Faces = !setup.Faces;
        Config.Save();
    }

    /// <summary> With nothing for adults only the speed is left of the reactions, and somebody set up by hand has no speed. </summary>
    private string NameOf(in Drawn it, Topic topic) => topic switch
    {
        Topic.Reactions => !it.Adult ? SpeedName : HasSpeed(it) ? TopicPages.Name(topic) : ReactionsName,
        Topic.Parts when !it.Mine => TheirParts,
        _ => TopicPages.Name(topic),
    };

    internal const string ClimaxFaceRow = "At the climax", SpeedName = "Speed", ReactionsName = "Reactions", TheirParts = "Parts";

    /// <summary> Only the user's own character and their companions have a speed of their own. </summary>
    private bool HasSpeed(in Drawn it) => it.Mine || Config.IsCompanion(it.Name);

    /// <summary> What a page is about; for somebody else in words about them, and only pairs' eyes are named where they see it. </summary>
    private string TipOf(in Drawn it, Topic topic)
    {
        if (it.Mine)
        {
            return (topic, it.Adult) switch
            {
                (Topic.Parts, false) => "Your hands: on or off, and Adjust for each. An extra arm from a mod too.",
                (Topic.Reactions, false) => "How fast your looping emotes play. Your pairs see it too.",
                (Topic.Face, false) => "The face you have when nothing goes on. Your pairs see it too.",
                _ => TopicPages.Tip(topic),
            };
        }

        // A companion's body moves for the user's pairs as well; its parts, and all of somebody set up by hand, are on this screen only.
        var seen = Config.IsCompanion(it.Name) ? "Your pairs see it too." : "On your screen only.";
        return topic switch
        {
            Topic.Parts => it.Adult ? "Its penis, vagina, anus and hands: on or off, and Adjust for each. On your screen only." : "Its hands: on or off, and Adjust for each.",
            Topic.Mouth => "Whether something can go in its mouth, and how it opens. On your screen only.",
            Topic.Openings => "How its vagina or anus opens, how wide, and the bulge. On your screen only.",
            Topic.Reactions => !it.Adult ? "How fast its looping emotes play. Your pairs see it too." : HasSpeed(it) ? "How much its body answers, trembles and bends, and how fast its emotes play." : "How much its body answers, trembles and bends. On your screen only.",
            Topic.Clothes => "Hold them with the mouse and pull, and they come off. Your pairs see it.",
            Topic.Jiggle => tileWords.Get(4, seen, string.Empty, static (a, _) => $"What jiggles, how much, and how soft it is. {a}"),
            _ => tileWords.Get(5, seen, string.Empty, static (a, _) => $"The faces it makes. {a}"),
        };
    }

    private readonly Phrases tileWords = new();

    /// <summary> In a few words how a topic stands, for its tile, and whether that is anything at all. </summary>
    private (string Words, bool Lit) StateOf(in Drawn it, Topic topic)
    {
        var setup = it.Setup;
        var receives = PlayRoles.Receives(PlayRoles.Effective(setup.Role));
        switch (topic)
        {
            case Topic.Parts:
                var (on, all) = CountParts(it);
                return (on == all ? "all on" : on == 0 ? "all off" : tileWords.Get(0, Number(on), Number(all), static (a, b) => $"{a} of {b} on"), on > 0);

            case Topic.Mouth:
                if (!receives)
                    return (LeftOut, false);
                var takes = PartTemplates.IsWanted(setup, PartTemplates.Mouth);
                return takes ? (MouthWhy(it, width: false).Words.Length == 0 && setup.MouthFace ? "opens wide" : "lips stay still", true)
                    : PartTemplates.IsWanted(setup, PartTemplates.Tongue) ? ("tongue only", true) : ("off", false);

            case Topic.Openings:
                if (!receives)
                    return (LeftOut, false);
                var opens = OpensNow(setup);
                var bulges = (setup.Sockets ?? []).Exists(s => s is { Bulge: true, BulgeSize: > 0f });
                return (opens switch
                {
                    0 => bulges ? "stay shut" : "stay shut, no bulge",
                    1 => bulges ? "open a set amount" : "set amount, no bulge",
                    _ => "as wide as what is in",
                }, opens > 0);

            case Topic.Reactions:
                var usual = !HasSpeed(it) || MathF.Abs(setup.AnimSpeed - 1f) < 0.005f;
                var speed = Number((int)MathF.Round(setup.AnimSpeed * 100f));
                if (!it.Adult)
                    return (tileWords.Get(1, speed, string.Empty, static (a, _) => $"{a} %"), !usual);
                var does = setup.Reacts ? setup.Excited ? "reacts, trembles" : "reacts" : setup.Excited ? "trembles" : "holds still";
                return (usual ? does : tileWords.Get(2, does, speed, static (a, b) => $"{a}, {b} %"), setup.Reacts || setup.Excited || !usual);

            case Topic.Jiggle:
                if (it.Body.NoAdult && !it.Adult)
                    return ("softness only", setup.Give > 0f);
                if (!setup.Jiggles || setup.Give <= 0f)
                    return ("off", false);
                var thrusts = it.Adult && Thrusts(setup);
                return setup.Sway ? (thrusts ? "moving, thrusts" : "when moving", true) : thrusts ? ("on thrusts", true) : ("softness only", false);

            case Topic.Clothes:
                var clothes = setup.Clothes;
                return !clothes.On ? ("stay on", false)
                    : (clothes.Top.Before != null, clothes.Bottom.Before != null) switch
                    {
                        (true, true) => ("both off", true),
                        (true, false) => ("top off", true),
                        (false, true) => ("bottom off", true),
                        _ => clothes is { Top.Stays: true, Bottom.Stays: true } ? ("both stay on", false) : ("come off by hand", true),
                    };

            default:
                if (!setup.Faces)
                    return ("off", false);
                var held = Expressions.Find(setup.HeldFace) is { } rest && (it.Adult || !rest.Adult) ? rest.Label : string.Empty;
                var during = it.Adult && Expressions.Find(setup.Expression) is { } face ? face.Label : string.Empty;
                if (held.Length > 0 || during.Length > 0)
                    return (held.Length == 0 ? during : during.Length == 0 ? held : tileWords.Get(3, held, during, static (a, b) => $"{a}, {b}"), true);
                return it.Adult && it.Mine && setup is { Climax: true, ClimaxFace: true } ? ("at the climax", true) : ("the game's own", false);
        }
    }

    private const string LeftOut = "off with this role";

    private static readonly string[] Numbers = Array.ConvertAll([.. System.Linq.Enumerable.Range(0, 201)], n => n.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static string Number(int n) => Numbers[Math.Clamp(n, 0, Numbers.Length - 1)];

    /// <summary> How many of the parts on My parts work, of those this body has. </summary>
    private (int On, int All) CountParts(in Drawn it)
    {
        var (setup, has, on, all) = (it.Setup, it.Has, 0, 0);
        void Count(bool there, bool works)
        {
            all += there ? 1 : 0;
            on += there && works ? 1 : 0;
        }

        if (it.Adult)
        {
            Count(has == null || it.Body.HardPenis || it.Body.PenisHidden || it.Body.SoftPenis, PartTemplates.IsOn(setup, PartTemplates.Plug) || PartTemplates.IsOn(setup, PartTemplates.SoftPlug));
            foreach (var id in (ReadOnlySpan<string>)[PartTemplates.Vagina, PartTemplates.Anus])
                Count(has == null || HasAll(has, PartTemplates.Find(id)!.Needs), PartTemplates.IsOn(setup, id));
            foreach (var plug in setup.Plugs ?? [])
                Count(plug is { Template.Length: 0 } && (has == null || FirstBone(plug.Bones) is { Length: > 0 } first && has.Contains(first)), plug?.Enabled == true);
            foreach (var socket in setup.Sockets ?? [])
                Count(socket is { Template.Length: 0 } && (has == null || has.Contains(socket.Bone)), socket?.Enabled == true);
        }

        foreach (var hand in setup.Hands ?? [])
            Count(hand != null && (has == null || has.Contains(hand.End)), hand?.Enabled == true);
        return (on, all);
    }

    /// <summary> Keep penis size is about every body on the screen: there with adult content on, whoever the user plays. </summary>
    private bool SizeShown(in Drawn it) => it.Mine && Config.AdultContent;

    // ---- as it comes, and back to it ----

    private CharacterSetup? comes;

    /// <summary> This character's setup as a new one would have it. </summary>
    private CharacterSetup AsItComes(CharacterSetup setup)
    {
        if (comes == null || comes.Name != setup.Name)
            comes = Config.FreshSetup(setup.Name);
        return comes;
    }

    private static readonly Dictionary<string, PlugSetup> PlugsAsTheyCome = new();
    private static readonly Dictionary<string, SocketSetup> SocketsAsTheyCome = new();
    private static readonly Dictionary<string, HandSetup> HandsAsTheyCome = new();

    private static PlugSetup AsItComes(PlugSetup plug) => PlugsAsTheyCome.TryGetValue(plug.Template, out var known) ? known : PlugsAsTheyCome[plug.Template] = Fresh(plug);
    private static SocketSetup AsItComes(SocketSetup socket) => SocketsAsTheyCome.TryGetValue(socket.Template, out var known) ? known : SocketsAsTheyCome[socket.Template] = Fresh(socket);
    private static HandSetup AsItComes(HandSetup hand) => HandsAsTheyCome.TryGetValue(hand.Template, out var known) ? known : HandsAsTheyCome[hand.Template] = Fresh(hand);

    private static bool Differs(float a, float b) => MathF.Abs(a - b) > 0.004f;

    // What Adjust can change of a ready-made part: the few sliders, and the bones picked by a click on the body.
    private static bool Moved(PlugSetup plug) => AsItComes(plug) is var was && (Differs(plug.Reach, was.Reach) || Differs(plug.Softness, was.Softness) || plug.Bones != was.Bones);
    private static bool Moved(SocketSetup socket) => AsItComes(socket) is var was && (Differs(socket.FullDepth, was.FullDepth) || socket.Offset != was.Offset || socket.Bone != was.Bone || Widened(socket));
    private static bool Moved(HandSetup hand) => AsItComes(hand) is var was && (Differs(hand.FingerCurl, was.FingerCurl) || hand.Offset != was.Offset
        || hand.Upper != was.Upper || hand.Lower != was.Lower || hand.End != was.End || hand.Grip != was.Grip);

    /// <summary> Whether a ready-made opening's Widens is not as it comes; the mouth has none. </summary>
    private static bool Widened(SocketSetup socket) => PartTemplates.Find(socket.Template) is { Opens: true } && Differs(PartTemplates.GetOpening(socket), PartTemplates.GetOpening(AsItComes(socket)));

    private static bool Moved(object? part) => part switch
    {
        PlugSetup { Template.Length: > 0 } plug => Moved(plug),
        SocketSetup { Template.Length: > 0 } socket => Moved(socket),
        HandSetup { Template.Length: > 0 } hand => Moved(hand),
        _ => false,
    };

    /// <summary> Whether a ready-made part can be there: the body has it, or is not here to tell. A part the body lacks has no row, so nothing of it counts or is put back. </summary>
    private static bool There(in Drawn it, string id)
    {
        if (it.Has == null)
            return true;
        if (id is PartTemplates.Plug or PartTemplates.SoftPlug)
            return it.Body.HardPenis || it.Body.PenisHidden || it.Body.SoftPenis;
        return PartTemplates.Find(id) is { } made && HasAll(it.Has, made.Needs);
    }

    /// <summary> Whether a ready-made giving part has a row: of the hard and the soft penis only the one that is used. </summary>
    private static bool HasRow(in Drawn it, PlugSetup plug)
        => There(it, plug.Template) && (plug.Template is not (PartTemplates.Plug or PartTemplates.SoftPlug) || ReferenceEquals(PenisOf(it.Setup, it.Body, out _), plug));

    /// <summary> Whether a soft part has a row: the body moves it, or is not here to tell. </summary>
    private static bool Moves(in Drawn it, SwayPart part) => it.Has == null || SwayParts.Has(part, it.Has);

    private static readonly string[] BodyParts = [PartTemplates.Vagina, PartTemplates.Anus], OralParts = [PartTemplates.Mouth, PartTemplates.Tongue];

    /// <summary> Whether anything on a topic's page is not as it comes: its tile has a dot, and its page Back to usual.
    /// The page's own switch counts for the tile alone: Back to usual leaves it as it is. </summary>
    private bool Changed(in Drawn it, Topic topic, bool ownSwitch)
    {
        var (setup, was) = (it.Setup, AsItComes(it.Setup));
        var (plugs, sockets) = (setup.Plugs ?? [], setup.Sockets ?? []);
        switch (topic)
        {
            case Topic.Parts:
                if (it.Adult)
                {
                    if (There(it, PartTemplates.Plug) && !PartTemplates.IsWanted(setup, PartTemplates.Plug) && !PartTemplates.IsWanted(setup, PartTemplates.SoftPlug))
                        return true;
                    foreach (var id in BodyParts)
                    {
                        if (There(it, id) && !PartTemplates.IsWanted(setup, id))
                            return true;
                    }

                    foreach (var plug in plugs)
                    {
                        if (plug is { Template.Length: > 0 } && !PartTemplates.IsOral(plug) && HasRow(it, plug) && Moved(plug))
                            return true;
                    }

                    foreach (var socket in sockets)
                    {
                        if (socket is { Template.Length: > 0 } && !PartTemplates.IsOral(socket) && There(it, socket.Template) && Moved(socket))
                            return true;
                    }
                }

                foreach (var hand in setup.Hands ?? [])
                {
                    if (hand is { Template.Length: > 0 } && There(it, hand.Template) && (!hand.Enabled || Moved(hand)))
                        return true;
                }

                return SizeShown(it) && Config.KeepOwnSize != Configuration.Defaults.KeepOwnSize;

            case Topic.Mouth:
                foreach (var id in OralParts)
                {
                    if (There(it, id) && !PartTemplates.IsWanted(setup, id))
                        return true;
                }

                if (setup.MouthFace != was.MouthFace || setup.MouthLean != was.MouthLean)
                    return true;
                foreach (var socket in sockets)
                {
                    if (socket is { Template.Length: > 0 } && PartTemplates.IsOral(socket) && (Moved(socket) || Differs(socket.FitWidth, 1f)))
                        return true;
                }

                foreach (var plug in plugs)
                {
                    if (plug is { Template.Length: > 0 } && PartTemplates.IsOral(plug) && Moved(plug))
                        return true;
                }

                return false;

            case Topic.Openings:
                foreach (var socket in sockets)
                {
                    if (socket == null)
                        continue;

                    // The bulge is one setting for every opening, those from mods too; the rest is for the ready-made ones.
                    if (!socket.Bulge || Differs(socket.BulgeSize, 1f) || Differs(socket.BulgeStays, CharacterSetup.UsualBulgeStays))
                        return true;
                    if (PartTemplates.Find(socket.Template) is not { Kind: PartKind.Socket })
                        continue;
                    var fresh = AsItComes(socket);
                    if (socket.AutoOpen != fresh.AutoOpen || socket.OpenToFit != fresh.OpenToFit || (socket.OpenToFit ? !PartTemplates.IsOral(socket) && Differs(socket.FitWidth, 1f) : Widened(socket)))
                        return true;
                }

                return false;

            case Topic.Reactions:
                if (HasSpeed(it) && Differs(setup.AnimSpeed, was.AnimSpeed))
                    return true;
                if (!it.Adult)
                    return false;
                foreach (var plug in plugs)
                {
                    if (plug is { FreeBend: false } && PartTemplates.BendsFree(plug))
                        return true;
                }

                return setup.Reacts != was.Reacts || setup.Reacts && Differs(setup.ReactStrength, was.ReactStrength) || setup.Excited != was.Excited || it.Mine && Config.RockWhenStill != Configuration.Defaults.RockWhenStill;

            case Topic.Jiggle:
                return Differs(setup.Give, was.Give) || !it.Body.NoAdult && (ownSwitch && setup.Jiggles != was.Jiggles || setup.Sway != was.Sway || setup.SwayFeel != was.SwayFeel
                    || Moves(it, SwayParts.Butt) && Differs(setup.SwayButt, was.SwayButt) || Moves(it, SwayParts.Thigh) && Differs(setup.SwayThighs, was.SwayThighs)
                    || Moves(it, SwayParts.Belly) && Differs(setup.SwayBelly, was.SwayBelly) || Moves(it, SwayParts.Chest) && Differs(setup.SwayChest, was.SwayChest))
                    || it.Adult && !Thrusts(setup);

            case Topic.Clothes:
                return ownSwitch && setup.Clothes.On || !setup.Clothes.Top.AsItComes || !setup.Clothes.Bottom.AsItComes || setup.Clothes.Dress != DressWhen.WhenTravel;

            default:
                return ownSwitch && setup.Faces != was.Faces || RestingShown(it) && (setup.HeldFace != was.HeldFace || setup.HeldFace.Length > 0 && Differs(setup.HeldFaceStrength, was.HeldFaceStrength))
                    || it.Adult && (setup.Expression != was.Expression || setup.Expression.Length > 0 && Differs(setup.ExpressionStrength, was.ExpressionStrength) || it.Mine && setup.ClimaxFace != was.ClimaxFace);
        }
    }

    /// <summary> False while the resting face is one for adults and that is off: the page says None then, and leaves the face for when it is on again. </summary>
    private static bool RestingShown(in Drawn it) => it.Adult || Expressions.Find(it.Setup.HeldFace) is not { Adult: true };

    /// <summary> Everything a topic's page shows back to how it comes, but not its own switch. What it gives back puts those same things as they were, and nothing else. </summary>
    private Action BackToUsual(Drawn it, Topic topic)
    {
        var (setup, was, undo) = (it.Setup, AsItComes(it.Setup), new List<Action>());
        void Put<T>(T now, T usual, Action<T> set)
        {
            undo.Add(() => set(now));
            set(usual);
        }

        void Wanted(string id, bool usual) => Put(PartTemplates.IsWanted(setup, id), usual, on => PartTemplates.Set(setup, id, on));

        void Plug(PlugSetup plug)
        {
            var fresh = AsItComes(plug);
            Put(plug.Reach, fresh.Reach, v => plug.Reach = v);
            Put(plug.Softness, fresh.Softness, v => plug.Softness = v);
            Put(plug.Bones, fresh.Bones, v => plug.Bones = v);
        }

        void Socket(SocketSetup socket)
        {
            var fresh = AsItComes(socket);
            Put(socket.FullDepth, fresh.FullDepth, v => socket.FullDepth = v);
            Put(socket.Offset, fresh.Offset, v => socket.Offset = v);
            if (socket.Bone != fresh.Bone)
            {
                // What reacts goes back to the very bones it was on, which need not be the opening's own.
                var bone = socket.Bone;
                var reacted = (socket.Reactions ?? []).ConvertAll(reaction => (Reaction: reaction, reaction.Bone));
                undo.Add(() =>
                {
                    socket.Bone = bone;
                    reacted.ForEach(was => was.Reaction.Bone = was.Bone);
                });
                MoveTo(socket, fresh.Bone);
            }

            Widens(socket);
        }

        void Widens(SocketSetup socket)
        {
            if (PartTemplates.Find(socket.Template) is { Opens: true })
                Put(PartTemplates.GetOpening(socket), PartTemplates.GetOpening(AsItComes(socket)), v => PartTemplates.SetOpening(socket, v));
        }

        switch (topic)
        {
            case Topic.Parts:
                if (it.Adult)
                {
                    if (There(it, PartTemplates.Plug) && !PartTemplates.IsWanted(setup, PartTemplates.Plug) && !PartTemplates.IsWanted(setup, PartTemplates.SoftPlug))
                        Wanted(softPick ? PartTemplates.SoftPlug : PartTemplates.Plug, true);
                    foreach (var id in BodyParts)
                    {
                        if (There(it, id))
                            Wanted(id, true);
                    }

                    foreach (var plug in setup.Plugs ?? [])
                    {
                        if (plug is { Template.Length: > 0 } && !PartTemplates.IsOral(plug) && HasRow(it, plug))
                            Plug(plug);
                    }

                    foreach (var socket in setup.Sockets ?? [])
                    {
                        if (socket is { Template.Length: > 0 } && !PartTemplates.IsOral(socket) && There(it, socket.Template))
                            Socket(socket);
                    }
                }

                if (SizeShown(it))
                    Put(Config.KeepOwnSize, Configuration.Defaults.KeepOwnSize, v => Config.KeepOwnSize = v);

                foreach (var hand in setup.Hands ?? [])
                {
                    if (hand is not { Template.Length: > 0 } || !There(it, hand.Template))
                        continue;
                    var fresh = AsItComes(hand);
                    Put(hand.Enabled, true, v => PartTemplates.SetOn(hand, v));
                    Put(hand.FingerCurl, fresh.FingerCurl, v => hand.FingerCurl = v);
                    Put(hand.Offset, fresh.Offset, v => hand.Offset = v);
                    Put((hand.Upper, hand.Lower, hand.End, hand.Grip), (fresh.Upper, fresh.Lower, fresh.End, fresh.Grip), v => (hand.Upper, hand.Lower, hand.End, hand.Grip) = v);
                }

                break;

            case Topic.Mouth:
                foreach (var id in OralParts)
                {
                    if (There(it, id))
                        Wanted(id, true);
                }

                Put(setup.MouthFace, was.MouthFace, v => setup.MouthFace = v);
                Put(setup.MouthLean, was.MouthLean, v => setup.MouthLean = v);
                foreach (var plug in setup.Plugs ?? [])
                {
                    if (plug is { Template.Length: > 0 } && PartTemplates.IsOral(plug))
                        Plug(plug);
                }

                foreach (var socket in setup.Sockets ?? [])
                {
                    if (socket is not { Template.Length: > 0 } || !PartTemplates.IsOral(socket))
                        continue;
                    Socket(socket);
                    Put(socket.FitWidth, 1f, v => socket.FitWidth = v);
                }

                break;

            case Topic.Openings:
                foreach (var socket in setup.Sockets ?? [])
                {
                    if (socket == null)
                        continue;
                    Put((socket.Bulge, socket.BulgeSize, socket.BulgeStays), (true, 1f, CharacterSetup.UsualBulgeStays), v => (socket.Bulge, socket.BulgeSize, socket.BulgeStays) = v);
                    if (PartTemplates.Find(socket.Template) is not { Kind: PartKind.Socket })
                        continue;
                    var fresh = AsItComes(socket);
                    Put((socket.AutoOpen, socket.OpenToFit), (fresh.AutoOpen, fresh.OpenToFit), v => (socket.AutoOpen, socket.OpenToFit) = v);
                    if (!PartTemplates.IsOral(socket))
                        Put(socket.FitWidth, 1f, v => socket.FitWidth = v);
                    Widens(socket);
                }

                break;

            case Topic.Reactions:
                if (HasSpeed(it))
                    Put(setup.AnimSpeed, was.AnimSpeed, v => setup.AnimSpeed = v);
                if (!it.Adult)
                    break;
                Put((setup.Reacts, setup.ReactStrength, setup.Excited, setup.ExcitedStrength), (was.Reacts, was.ReactStrength, was.Excited, was.ExcitedStrength),
                    v => (setup.Reacts, setup.ReactStrength, setup.Excited, setup.ExcitedStrength) = v);
                foreach (var plug in setup.Plugs ?? [])
                {
                    if (plug != null && PartTemplates.BendsFree(plug))
                        Put(plug.FreeBend, true, v => plug.FreeBend = v);
                }

                if (it.Mine)
                    Put(Config.RockWhenStill, Configuration.Defaults.RockWhenStill, v => Config.RockWhenStill = v);
                break;

            case Topic.Jiggle:
                Put(setup.Give, was.Give, v => setup.Give = v);
                if (!it.Body.NoAdult)
                {
                    Put((setup.Sway, setup.SwayFeel), (was.Sway, was.SwayFeel), v => (setup.Sway, setup.SwayFeel) = v);
                    if (Moves(it, SwayParts.Butt))
                        Put(setup.SwayButt, was.SwayButt, v => setup.SwayButt = v);
                    if (Moves(it, SwayParts.Thigh))
                        Put(setup.SwayThighs, was.SwayThighs, v => setup.SwayThighs = v);
                    if (Moves(it, SwayParts.Belly))
                        Put(setup.SwayBelly, was.SwayBelly, v => setup.SwayBelly = v);
                    if (Moves(it, SwayParts.Chest))
                        Put(setup.SwayChest, was.SwayChest, v => setup.SwayChest = v);
                }

                foreach (var socket in setup.Sockets ?? [])
                {
                    if (it.Adult && socket != null)
                        Put(socket.Impacts, true, v => socket.Impacts = v);
                }

                break;

            case Topic.Clothes:
                foreach (var side in (ClothesSide[])[setup.Clothes.Top, setup.Clothes.Bottom])
                    Put((side.Stays, side.First, side.Then), (false, new Garment(), null), v => (side.Stays, side.First, side.Then) = v);
                Put(setup.Clothes.Dress, DressWhen.WhenTravel, v => setup.Clothes.Dress = v);
                break;

            case Topic.Face:
                if (RestingShown(it))
                    Put((setup.HeldFace, setup.HeldFaceStrength), (was.HeldFace, was.HeldFaceStrength), v => (setup.HeldFace, setup.HeldFaceStrength) = v);
                if (it.Adult)
                    Put((setup.Expression, setup.ExpressionStrength), (was.Expression, was.ExpressionStrength), v => (setup.Expression, setup.ExpressionStrength) = v);
                if (it is { Adult: true, Mine: true })
                    Put(setup.ClimaxFace, was.ClimaxFace, v => setup.ClimaxFace = v);
                break;
        }

        adjusting = null;
        Config.Save();
        return () =>
        {
            for (var i = undo.Count - 1; i >= 0; i--)
                undo[i]();
            adjusting = null;
            Config.Save();
        };
    }

    /// <summary> Moves an opening to another bone, with what reacts on that very bone, as picking it on the body does. </summary>
    private static void MoveTo(SocketSetup socket, string bone)
    {
        foreach (var reaction in socket.Reactions ?? [])
        {
            if (reaction.Bone == socket.Bone)
                reaction.Bone = bone;
        }

        socket.Bone = bone;
    }

    // ---- the pages ----

    private bool BeginPage(Drawn it, Topic topic, float rows = 4f)
        => Pages.Begin(topic, NameOf(it, topic), TipOf(it, topic), Changed(it, topic, ownSwitch: false), () => BackToUsual(it, topic), rows);

    private bool BeginPage(Drawn it, Topic topic, ref bool on, out bool flipped)
        => Pages.Begin(topic, NameOf(it, topic), TipOf(it, topic), Changed(it, topic, ownSwitch: false), () => BackToUsual(it, topic), ref on, true, out flipped);

    /// <summary> Above rows the role leaves out: that it does, and that they can be set all the same. They are dim until <see cref="RoleEnds"/>. </summary>
    private static bool RoleLeavesOut(CharacterSetup setup, bool giving, bool mine)
    {
        var role = PlayRoles.Effective(setup.Role);
        if (giving ? PlayRoles.Gives(role) : PlayRoles.Receives(role))
            return false;

        var line = OffLine(role, giving, mine);
        ImGui.TextColored(Theme.Faint, line);
        Seen?.GroupLines.Add(line);
        HelpLine.Kept($"{line[..^1]}, but kept.");
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.55f);
        return true;
    }

    private static void RoleEnds(bool leftOut)
    {
        if (!leftOut)
            return;

        ImGui.PopStyleVar();
        HelpLine.Kept(string.Empty);
    }

    private void DrawPartsPage(in Drawn it)
    {
        if (!BeginPage(it, Topic.Parts))
        {
            TopicPages.End();
            return;
        }

        var (setup, seen) = (it.Setup, Seen);
        if (seen != null)
            seen.FineTune = true;
        missing.Clear();
        var role = PlayRoles.Effective(setup.Role);
        if (it.Adult)
        {
            GatherGiving(setup, it.Has, it.Body);
            DrawGroup(setup, it.Member, it.Has != null, "As giver", PlayRoles.Gives(role) ? null : OffLine(role, giving: true, it.Mine));
            GatherReceiving(setup, it.Has);
            DrawGroup(setup, it.Member, it.Has != null, "As receiver", PlayRoles.Receives(role) ? null : OffLine(role, giving: false, it.Mine));
        }

        GatherHands(setup, it.Has);
        DrawGroup(setup, it.Member, it.Has != null, "Hands", null);
        DrawMissing();

        // One setting for every body on the screen, so it is there whatever the role is.
        if (SizeShown(it))
        {
            Ui.RowLine();
            var size = Config.KeepOwnSize;
            Ui.NotUsual = size != Configuration.Defaults.KeepOwnSize;
            if (Ui.SwitchRow(IntimatePanel.SizeRow, "Some animations shrink or stretch it. On: everyone keeps their own size, not only you. Off: as the animation has it.", ref size))
            {
                Config.KeepOwnSize = size;
                Config.Save();
            }
        }

        ImGui.Spacing();
        DrawAddPart(setup, it.Member, it.Has != null, it.Adult);
        DrawPartMessage(setup);
        TopicPages.End();
    }

    /// <summary> The parts this body lacks, named once in place of a row each. </summary>
    private void DrawMissing()
    {
        if (missing.Count == 0)
            return;

        if (!System.Linq.Enumerable.SequenceEqual(missing, missingLast))
        {
            missingLast.Clear();
            missingLast.AddRange(missing);
            missingWords = $"Not on this body: {string.Join(", ", missing)}.";
        }

        Ui.Wrapped(missingWords, Theme.Faint);
        if (Seen is { } seen)
            seen.Missing = missingWords;
    }

    private void DrawMouthPage(in Drawn it)
    {
        if (!BeginPage(it, Topic.Mouth))
        {
            TopicPages.End();
            return;
        }

        var (setup, mine) = (it.Setup, it.Mine);
        var left = RoleLeavesOut(setup, giving: false, mine);
        missing.Clear();
        fineRows.Clear();
        GatherOral(setup, it.Has, mine);
        DrawGroup(setup, it.Member, it.Has != null, string.Empty, null);
        DrawMissing();
        Ui.RowLine();

        var mouths = (setup.Sockets ?? []).FindAll(s => s != null && s.Template == PartTemplates.Mouth);
        var (why, go) = MouthWhy(it, width: false);
        HelpLine.Because(why, go);
        var opens = setup.MouthFace;
        Ui.NotUsual = !opens;
        if (Ui.SwitchRow(RoundRow, "Lips and jaw open wide around what is in the mouth.", ref opens))
        {
            setup.MouthFace = opens;
            Config.Save();
        }

        HelpLine.Works();
        (why, go) = MouthWhy(it, width: true);
        HelpLine.Because(why, go);
        var wide = (mouths.Count > 0 ? mouths[0].FitWidth : 1f) * 100f;
        Ui.NotUsual = Differs(wide, 100f);
        if (Ui.SliderRow("Mouth: how wide", "100 % is just as wide as what is in the mouth. More opens lips and jaw wider.", ref wide,
                CharacterSetup.MinFitWidth * 100f, CharacterSetup.MaxFitWidth * 100f, "%.0f %%", 100f, out var settled))
            mouths.ForEach(s => s.FitWidth = Math.Clamp(wide / 100f, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth));
        if (settled)
            Config.Save();

        var lean = setup.MouthLean;
        Ui.NotUsual = lean;
        if (Ui.SwitchRow("Head leans in", "The head turns to meet what comes into the mouth at a slant.", ref lean))
        {
            setup.MouthLean = lean;
            Config.Save();
        }

        HelpLine.Works();
        RoleEnds(left);
        TopicPages.End();
    }

    internal const string RoundRow = "Mouth opens round it", OpensRow = "Opens up", MovingRow = "When moving";

    /// <summary> Why the rows of the mouth do nothing right now, and the way to what they need; "width": those that hang on the lips opening as well. </summary>
    private (string Words, Action? Go) MouthWhy(in Drawn it, bool width)
    {
        var setup = it.Setup;
        if (!Config.IntimateMode)
            return ("Switch on \"Intimate mode\" first, on Intimate. Click to go there.", () => GoTo?.Invoke("Intimate mode", Topic.Home, MainItem.Intimate));
        if (!PartTemplates.IsWanted(setup, PartTemplates.Mouth))
            return (it.Mine ? "Switch on \"Penis in my mouth\" first." : "Switch on \"Penis in the mouth\" first.", null);
        if (!setup.Faces)
            return ("Switch on \"Face\" first. Click to go there.", () => GoTo?.Invoke("Face", Topic.Face, MainItem.Body));
        if (!(setup.Sockets ?? []).Exists(s => s != null && s.Template == PartTemplates.Mouth && s.AutoOpen))
            return ("\"Opens up\" is on Stays shut, under Openings. Click to go there.", () => GoTo?.Invoke(OpensRow, Topic.Openings, MainItem.Body));
        return width && !setup.MouthFace ? ("Switch on \"Mouth opens round it\" first.", null) : (string.Empty, null);
    }

    private static readonly string[] OpensChoices = ["Stays shut", "A set amount", "As wide as what is in"], MouthOpensChoices = ["Stays shut", "Opens"];

    /// <summary> The openings that come with Entwine, the mouth too. </summary>
    private static List<SocketSetup> Opening(CharacterSetup setup) => (setup.Sockets ?? []).FindAll(s => s != null && PartTemplates.Find(s.Template) is { Kind: PartKind.Socket });

    /// <summary> What the openings do as something goes in, by its place in the choice: stay shut, open a set amount, or as wide as what is in. </summary>
    private static int OpensNow(CharacterSetup setup)
    {
        var opening = Opening(setup);
        var fitting = opening.FindAll(s => SurfaceRules.HasEdge(s.Template));
        return !opening.TrueForAll(s => s.AutoOpen) ? 0 : fitting.Count > 0 && fitting.TrueForAll(s => s.OpenToFit) ? 2 : 1;
    }

    private void DrawOpeningsPage(in Drawn it)
    {
        if (!BeginPage(it, Topic.Openings))
        {
            TopicPages.End();
            return;
        }

        var setup = it.Setup;
        var sockets = (setup.Sockets ?? []).FindAll(s => s != null);
        if (sockets.Count == 0)
        {
            Ui.Wrapped("Switch on a vagina, anus or mouth first, under My parts and Mouth.", Theme.Muted);
            TopicPages.End();
            return;
        }

        var left = RoleLeavesOut(setup, giving: false, it.Mine);
        var opening = Opening(setup);
        if (opening.Count > 0)
        {
            var fitting = opening.FindAll(s => SurfaceRules.HasEdge(s.Template));
            var now = OpensNow(setup);
            Ui.NotUsual = now != 1;
            if (Ui.ChoiceRow(OpensRow, "What an opening does as something goes in. A mouth opens too, unless it stays shut.", ref now, fitting.Count > 0 ? OpensChoices : MouthOpensChoices))
            {
                opening.ForEach(s => s.AutoOpen = now > 0);
                if (now > 0)
                    fitting.ForEach(s => s.OpenToFit = now == 2);
                Config.Save();
            }

            HelpLine.Because(now == 0 ? "\"Opens up\" is on Stays shut." : string.Empty);
            var wider = opening.FindAll(s => PartTemplates.Find(s.Template) is { Opens: true });
            if (now == 2)
            {
                var wide = fitting[0].FitWidth * 100f;
                Ui.NotUsual = Differs(wide, 100f);
                if (Ui.SliderRow(WideRow, "How wide a vagina or anus opens. 100 %: as wide as what is in.", ref wide,
                        CharacterSetup.MinFitWidth * 100f, CharacterSetup.MaxFitWidth * 100f, "%.0f %%", 100f, out var settled))
                    fitting.ForEach(s => s.FitWidth = Math.Clamp(wide / 100f, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth));
                if (settled)
                    Config.Save();
            }
            else if (wider.Count > 0)
            {
                var usual = PartTemplates.GetOpening(AsItComes(wider[0])) * 100f;
                var wide = PartTemplates.GetOpening(wider[0]) * 100f;
                Ui.NotUsual = wider.Exists(s => Differs(PartTemplates.GetOpening(s), PartTemplates.GetOpening(AsItComes(s))));
                if (Ui.SliderRow(WideRow, "How much wider a vagina and an anus get, both at once. Each on its own is Widens, under Adjust on My parts.", ref wide, 0f, 100f, "%.0f %% wider", usual, out var settled))
                    wider.ForEach(s => PartTemplates.SetOpening(s, Math.Clamp(wide / 100f, 0f, 1f)));
                if (settled)
                    Config.Save();
            }

            HelpLine.Works();
        }

        var bulges = sockets.TrueForAll(s => s.Bulge);
        Ui.NotUsual = !bulges || Differs(sockets[0].BulgeSize, 1f);
        if (LevelRow("bulge", "Bulge", "Belly, or throat, bulges where the tip is. 0 is off.", bulges, sockets[0].BulgeSize, CharacterSetup.MaxBulgeSize) is { } g)
            sockets.ForEach(s => (s.Bulge, s.BulgeSize) = (g > 0f, g > 0f ? g : s.BulgeSize));

        // What stays of it is of the belly alone: a mouth swallows, and holds nothing.
        if (sockets.Find(s => s.Template is PartTemplates.Vagina or PartTemplates.Anus) is { } holds)
        {
            HelpLine.Because(Config.CumEnabled ? string.Empty : "Switch on \"Cum\" first, on Intimate. Click to go there.",
                Config.CumEnabled ? null : () => GoTo?.Invoke("Cum", Topic.Cum, MainItem.Intimate));
            Ui.NotUsual = Differs(holds.BulgeStays, CharacterSetup.UsualBulgeStays);
            if (LevelRow("stays", StaysRow, "While cum is held inside, so much of the bulge stays on the belly, and the opening stays a little open with the cum showing in it. 0 is off.",
                    holds.BulgeStays > 0f, holds.BulgeStays, 1f, CharacterSetup.UsualBulgeStays, "50 %") is { } k)
                sockets.ForEach(s => s.BulgeStays = k);
            HelpLine.Works();
        }

        RoleEnds(left);
        TopicPages.End();
    }

    internal const string WideRow = "How wide", StaysRow = "Stays while full";

    private void DrawReactionsPage(in Drawn it)
    {
        if (!BeginPage(it, Topic.Reactions))
        {
            TopicPages.End();
            return;
        }

        var setup = it.Setup;
        if (it.Adult)
        {
            Ui.NotUsual = !setup.Reacts || Differs(setup.ReactStrength, 1f);
            if (LevelRow("react", "Body reacts", "Hips tilt to meet what is in and go along with each thrust; ears twitch and a tail wags, for a kiss and a hug too. 0 is off.",
                    setup.Reacts, setup.ReactStrength, CharacterSetup.MaxReactStrength) is { } r)
                (setup.Reacts, setup.ReactStrength) = (r > 0f, r > 0f ? r : setup.ReactStrength);

            Ui.NotUsual = setup.Excited;
            if (LevelRow("excited", "Trembles", "Shakes a little, more when deep or touched. 0 is off.", setup.Excited, setup.ExcitedStrength, CharacterSetup.MaxExcitedStrength, usual: 0f) is { } t)
                (setup.Excited, setup.ExcitedStrength) = (t > 0f, t > 0f ? t : setup.ExcitedStrength);

            var bending = (setup.Plugs ?? []).FindAll(p => p != null && PartTemplates.BendsFree(p));
            if (bending.Count > 0)
            {
                var gives = PlayRoles.Gives(PlayRoles.Effective(setup.Role));
                if (!gives)
                {
                    HelpLine.Kept($"{OffLine(PlayRoles.Effective(setup.Role), giving: true, it.Mine)[..^1]}, but kept.");
                    ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.55f);
                }

                var bends = bending.TrueForAll(p => p.FreeBend);
                Ui.NotUsual = !bends;
                if (Ui.SwitchRow("Bends against bodies", "The penis bends out of the way when it bumps into a body. Off, it follows its animation.", ref bends))
                {
                    bending.ForEach(p => p.FreeBend = bends);
                    Config.Save();
                }

                RoleEnds(!gives);
            }

            if (it.Mine)
            {
                HelpLine.Because(Config.IntimateMode ? string.Empty : "Switch on \"Intimate mode\" first, on Intimate. Click to go there.", () => GoTo?.Invoke("Intimate mode", Topic.Home, MainItem.Intimate));
                var rock = Config.RockWhenStill;
                Ui.NotUsual = rock;
                if (Ui.SwitchRow(IntimatePanel.RockRow, "With somebody, and no looping animation to slow, the hips move at the pace by themselves.", ref rock))
                {
                    Config.RockWhenStill = rock;
                    Config.Save();
                }

                HelpLine.Works();
            }
        }

        if (HasSpeed(it))
        {
            HelpLine.Because(Config.Works ? string.Empty : Config.OffWords);
            Ui.NotUsual = Differs(setup.AnimSpeed, 1f);
            DrawSpeedRow(setup, it.Mine, true);
            HelpLine.Works();
        }

        TopicPages.End();
    }

    /// <summary> Whether the body jiggles with thrusts: one switch for every opening. </summary>
    private static bool Thrusts(CharacterSetup setup) => (setup.Sockets ?? []).TrueForAll(s => s == null || s.Impacts);

    private void DrawJigglePage(in Drawn it)
    {
        var (setup, has) = (it.Setup, it.Has);
        var noAdult = it.Body.NoAdult;
        var jiggles = setup.Jiggles;
        bool begun, flipped = false;
        if (noAdult)
            begun = BeginPage(it, Topic.Jiggle);
        else
            begun = BeginPage(it, Topic.Jiggle, ref jiggles, out flipped);
        if (flipped)
        {
            setup.Jiggles = jiggles;
            Config.Save();
        }

        if (!begun)
        {
            TopicPages.End();
            return;
        }

        // Without any give nothing on this body can jiggle.
        var why = !setup.Jiggles ? "Jiggle is off: switch it on above." : setup.Give <= 0f ? "\"Softness\" is at 0 %, and that stops it." : string.Empty;
        if (!noAdult)
        {
            HelpLine.Because(why);
            var on = setup.Sway;
            Ui.NotUsual = on;
            if (Ui.SwitchRow(MovingRow, "Butt, thighs and belly lag a little behind a walk, a jump or a dance, and swing back.", ref on, Theme.Blend(0.5f)))
            {
                setup.Sway = on;
                Config.Save();
            }

            HelpLine.Works();
            HelpLine.Because(why.Length > 0 ? why : setup.Sway ? string.Empty : "Switch on \"When moving\" first.");
            ImGui.Indent(Under);
            var without = SwayMissing(has);
            if (without.Length > 0)
                Ui.Wrapped(without, Theme.Muted);
            JiggleRow(SwayParts.Butt, "Butt", has, setup.SwayButt, v => setup.SwayButt = v);
            JiggleRow(SwayParts.Thigh, "Thighs", has, setup.SwayThighs, v => setup.SwayThighs = v);
            JiggleRow(SwayParts.Belly, "Belly", has, setup.SwayBelly, v => setup.SwayBelly = v);
            JiggleRow(SwayParts.Chest, "Chest", has, setup.SwayChest, v => setup.SwayChest = v, "The game moves the chest already: more here comes on top of that. 0 is off.", usual: 0f);
            var feel = (int)setup.SwayFeel;
            Ui.NotUsual = setup.SwayFeel != SwayFeel.Soft;
            if (Ui.ChoiceRow("How it moves", "Firm: quick and small. Soft: in between. Heavy: slow and big.", ref feel, FeelChoices))
            {
                setup.SwayFeel = (SwayFeel)Math.Clamp(feel, 0, FeelChoices.Length - 1);
                Config.Save();
            }

            ImGui.Unindent(Under);
            HelpLine.Works();
        }

        var sockets = setup.Sockets ?? [];
        if (it.Adult && sockets.Exists(s => s != null))
        {
            HelpLine.Because(why);
            var jiggle = Thrusts(setup);
            Ui.NotUsual = !jiggle;
            if (Ui.SwitchRow("On thrusts", "A jiggle with each thrust: more the harder it lands and the nearer the two bodies come.", ref jiggle))
            {
                foreach (var socket in sockets)
                {
                    if (socket != null)
                        socket.Impacts = jiggle;
                }

                Config.Save();
            }

            HelpLine.Works();
        }

        // How soft the body is under a hand has nothing to do with the switch.
        var soft = setup.Give * 100f;
        Ui.NotUsual = Differs(soft, 100f);
        if (Ui.SliderRow("Softness", it.Mine
                ? "How much your body gives under a hand or a bump. 0 %: firm, and nothing jiggles. 100 %: normal. 150 %: extra soft."
                : touchWords.Get(106, it.Name, string.Empty, static (a, _) => $"How much {a}'s body gives under a hand or a bump. 0 %: firm, and nothing jiggles. 100 %: normal. 150 %: extra soft."),
                ref soft, 0f, 150f, "%.0f %%", 100f, out var softDone))
            setup.Give = Math.Clamp(soft / 100f, 0f, 1.5f);
        if (softDone)
            Config.Save();

        TopicPages.End();
    }

    private void DrawFacePage(in Drawn it)
    {
        var setup = it.Setup;
        var makes = setup.Faces;
        var begun = BeginPage(it, Topic.Face, ref makes, out var flipped);
        if (flipped)
        {
            setup.Faces = makes;
            Config.Save();
        }

        if (!begun)
        {
            TopicPages.End();
            return;
        }

        var (faces, choices) = it.Adult ? (Expressions.All, FaceChoices) : (PlainFaces, PlainFaceChoices);
        var off = setup.Faces ? string.Empty : "Face is off: switch it on above.";
        var at = Array.FindIndex(faces, e => e.Id == setup.HeldFace) + 1;
        HelpLine.Because(off);
        Ui.NotUsual = at > 0;
        if (Ui.ChoiceRow(RestingRow, at > 0 ? faces[at - 1].Description : "None: the face stays the game's own.", ref at, choices))
        {
            setup.HeldFace = at <= 0 ? Expressions.None : faces[at - 1].Id;
            Config.Save();
        }

        HelpLine.Works();
        DrawFaceStrength("held", off.Length > 0 ? off : at > 0 ? string.Empty : "Pick a \"Resting face\" first.", setup.HeldFaceStrength, v => setup.HeldFaceStrength = v);
        if (!it.Adult)
        {
            TopicPages.End();
            return;
        }

        var during = Array.FindIndex(Expressions.All, e => e.Id == setup.Expression) + 1;
        HelpLine.Because(off);
        Ui.NotUsual = during > 0;
        if (Ui.ChoiceRow(DuringRow, during > 0 ? Expressions.All[during - 1].Description : "A face while something is in, more the deeper. It takes over from the resting face.", ref during, FaceChoices))
        {
            setup.Expression = during <= 0 ? Expressions.None : Expressions.All[during - 1].Id;
            Config.Save();
        }

        HelpLine.Works();
        DrawFaceStrength("during", off.Length > 0 ? off : during > 0 ? string.Empty : "Pick a face for \"While it goes on\" first.", setup.ExpressionStrength, v => setup.ExpressionStrength = v);

        if (it.Mine)
        {
            HelpLine.Because(off.Length > 0 ? off : setup.Climax ? string.Empty : "\"My climax\" is off, under Pace and climax. Click to go there.",
                off.Length > 0 ? null : () => GoTo?.Invoke("My climax", Topic.Pace, MainItem.Intimate));
            var climax = setup.ClimaxFace;
            Ui.NotUsual = !climax;
            if (Ui.SwitchRow(ClimaxFaceRow, "Your face shows the climax.", ref climax))
            {
                setup.ClimaxFace = climax;
                Config.Save();
            }

            HelpLine.Works();
        }

        TopicPages.End();
    }

    internal const string RestingRow = "Resting face", DuringRow = "While it goes on";

    /// <summary> How strong a face is, right under the one it belongs to. </summary>
    private void DrawFaceStrength(string id, string why, float strength, Action<float> set)
    {
        ImGui.PushID(id);
        ImGui.Indent(Under);
        HelpLine.Because(why);
        var percent = strength * 100f;
        Ui.NotUsual = why.Length == 0 && Differs(percent, 100f);
        if (Ui.SliderRow("How strong", "100 %: the face as made. Less for a hint of it, more to overdo it.", ref percent, 10f, CharacterSetup.MaxFaceStrength * 100f, "%.0f %%", 100f, out var done))
            set(Math.Clamp(percent / 100f, 0.1f, CharacterSetup.MaxFaceStrength));
        if (done)
            Config.Save();
        HelpLine.Works();
        ImGui.Unindent(Under);
        ImGui.PopID();
    }
}
