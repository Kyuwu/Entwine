using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The rest of the Overview tab, round its large card: what somebody asks, everybody else who is near as a tile each, the user's own switches in one line, and who is not there to do anything
/// with. </summary>
internal sealed partial class MainWindow
{
    // ---- who is near ----

    /// <summary> A tile: somebody, or two who do something together; or a companion that is at home. </summary>
    private readonly record struct NearTile(string Key, SceneMember? One, SceneMember? Other, string Words, Vector4 Ink, bool Wrong = false, CompanionConfig? Home = null, bool Holds = false)
    {
        /// <summary> One of the user's own companions, out beside them: its body can be edited from here. </summary>
        public bool Edits => Other == null && One is { FromCompanion: true };
    }

    private readonly List<NearTile> nearTiles = new();
    private readonly List<SceneMember> nearAway = new(), nearNone = new();
    private int homeLeft;

    /// <summary> Whose tile is open; empty for none. </summary>
    private string openTile = string.Empty;

    /// <summary> So many companions that are at home are shown at the most, where nobody else is near. </summary>
    private const int MostHome = 4;

    /// <summary> Everybody but whoever is on the large card, sorted: a tile for whom something can be done with, a word for the others. </summary>
    private void GatherNear(SceneMember? own, in NowOf now)
    {
        nearTiles.Clear();
        nearAway.Clear();
        nearNone.Clear();
        homeLeft = 0;
        var scene = plugin.Deformer.Scene;
        var strangers = now.Member is { FromCompanion: false };
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (ReferenceEquals(member, own) || ReferenceEquals(member, now.Member))
                continue;
            if (!member.Present)
            {
                nearAway.Add(member);
                continue;
            }

            if (member.Source == SetupSource.None)
            {
                // One who is paused has a line of their own.
                if (!IsPausedHere(member.Name))
                    nearNone.Add(member);
                continue;
            }

            strangers |= !member.FromCompanion;
            if (InTile(member))
                continue;
            if (PairedUp(member, own, now.Member) is var (other, both) && other != null)
            {
                nearTiles.Add(new NearTile(phrases.Get(120, member.Name, other.Name, static (a, b) => $"{a}|{b}"), member, other, both, Theme.Muted));
                continue;
            }

            var (words, ink, wrong) = Doing(member, own);
            nearTiles.Add(new NearTile(member.Name, member, null, words, ink, wrong, Holds: ink == Theme.Lilac));
        }

        // Nobody but companions: those at home can be called from here.
        if (strangers || !Config.Works || plugin.Companions is not { } service || Config.Companions is not { } saved)
            return;

        var home = 0;
        foreach (var config in saved)
        {
            var view = service.View(config);
            if (view.Out || view.ComingBack || plugin.Deformer.Find(config.Name) != null)
                continue;
            if (home++ >= MostHome)
            {
                homeLeft++;
                continue;
            }

            var wrong = view.Note is { Length: > 0 };
            nearTiles.Add(new NearTile(config.Name, null, null, wrong ? view.Note! : "click to summon", wrong ? Theme.Warn : Theme.Faint, wrong, config));
        }
    }

    private bool IsPausedHere(string name)
    {
        foreach (var rule in plugin.Pairing.PausedHere)
        {
            if (rule.Identity.Length > name.Length && rule.Identity[name.Length] == '@' && rule.Identity.StartsWith(name, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private bool InTile(SceneMember member)
    {
        foreach (var tile in nearTiles)
        {
            if (ReferenceEquals(tile.Other, member))
                return true;
        }

        return false;
    }

    /// <summary> Who of the others, but not whoever is on the large card, does something together with this one, and what. </summary>
    private (SceneMember? Other, string Words) PairedUp(SceneMember member, SceneMember? own, SceneMember? shown)
    {
        if (!Config.Works)
            return (null, string.Empty);

        if (CoupleOf(member.Name) is { } couple && plugin.Deformer.Find(couple.One == member.Name ? couple.Other : couple.One) is { Present: true } plays && !ReferenceEquals(plays, own) && !ReferenceEquals(plays, shown))
            return (plays, phrases.Get(121, couple.Title, string.Empty, static (a, _) => $"{a}, together"));

        foreach (var other in plugin.Deformer.Scene)
        {
            if (ReferenceEquals(other, member) || ReferenceEquals(other, own) || ReferenceEquals(other, shown) || !other.Present || other.Source == SetupSource.None || InTile(other))
                continue;
            if (Between(member.Runtime, other.Runtime) is { Length: > 0 } words)
                return (other, words);
        }

        return (null, string.Empty);
    }

    /// <summary> What two others do together, by what is seen of them; empty for nothing. </summary>
    private string Between(Member one, Member other)
        => Config.AdultContent && Together.Inside(one, other, out _) != null ? "very close together"
            : Together.Hug(one, other) == TogetherNow.Now ? "hugging each other"
            : Together.HoldHands(one, other) == TogetherNow.Now ? "holding hands" : string.Empty;

    /// <summary> What somebody does, in a few words: with the user, by themself, or else who they are. In the colour of a warning only where something does not get through. <paramref name="alone"/>: on
    /// the large card, which says itself what they do with the user. </summary>
    private (string Words, Vector4 Ink, bool Wrong) Doing(SceneMember member, SceneMember? own, bool alone = false)
    {
        if (!member.Present)
            return ("not here right now", Theme.Muted, false);
        if (!Config.Works)
            return (KindWords(member), Theme.Muted, false);

        var them = member.Runtime;
        var first = First(member.Name);
        if (!alone && own is { Present: true })
        {
            var me = own.Runtime;
            var with = Config.AdultContent && Together.Inside(me, them, out var mine) != null ? mine ? "you are in them" : "in you"
                : Together.Hug(me, them) == TogetherNow.Now ? "hugging you"
                : Together.HoldHands(me, them) == TogetherNow.Now ? "holding your hand"
                : Touches(them, me) ? "touching you" : string.Empty;
            if (with.Length > 0)
                return (with, Theme.Lilac, false);
        }

        if (CoupleOf(member.Name) is { } couple)
            return (phrases.Get(122, couple.Title, First(couple.One == member.Name ? couple.Other : couple.One), static (a, b) => $"{a} with {b}"), Theme.Muted, false);

        if (member.FromCompanion && CompanionOf(member.Name) is { } config && plugin.Companions?.View(config) is { } view)
        {
            var state = RowOf(view);
            if (view.Note is { Length: > 0 } || view.LookProblem is { Length: > 0 })
                return (state.Words, Theme.Warn, true);
            return (them.Animated ? "dancing along" : view.Looping ? "in an emote" : state.Words, Theme.Muted, false);
        }

        if (them.Animated)
            return ("in an animation", Theme.Muted, false);
        if (IsOlder(member))
            return ("needs a newer Entwine", Theme.Warn, true);
        if (member.Looping)
            return (member.LoopName.Length > 0 && !member.LoopName.StartsWith("emote #", StringComparison.Ordinal) ? member.LoopName : "in an emote", Theme.Muted, false);
        return (KindWords(member), Theme.Muted, false);
    }

    private bool IsOlder(SceneMember member)
        => member.Source == SetupSource.Pair && plugin.Animations is { } stage && stage.PersonOf(member.Name) is { } person && stage.WhyNotWith(person) == AnimSession.Older;

    private CompanionConfig? CompanionOf(string name)
    {
        foreach (var config in Config.Companions ?? [])
        {
            if (config.Name == name)
                return config;
        }

        return null;
    }

    /// <summary> Who somebody is to the user, while they do nothing worth a word. </summary>
    private string KindWords(SceneMember member) => member.Source switch
    {
        SetupSource.Pair when IsMirror(member) => phrases.Get(123, plugin.Companions!.OwnerOfMirror(member.Name), string.Empty, static (a, _) => $"{ToolsView.FirstName(a)}'s companion"),
        SetupSource.Pair => member.Received is { Trust: not Trust.Pair } ? "just met" : "paired with you",
        SetupSource.Debug when member.FromCompanion => "your companion",
        SetupSource.Debug when member.FromActor => "Brio actor",
        SetupSource.Debug => "only on your screen",
        _ => "without Entwine",
    };

    /// <summary> And in a sentence, for their menu and their open tile. </summary>
    private string KindTip(SceneMember member) => member.Source switch
    {
        SetupSource.Pair when IsMirror(member) => phrases.Get(6, plugin.Companions!.OwnerOfMirror(member.Name), string.Empty, static (a, _) => $"{a}'s companion. It uses {a}'s places. What you do to it stays on your screen."),
        SetupSource.Pair => member.Received is { Trust: not Trust.Pair } ? "Just met, on Anyone near. Paired until you part." : "Paired. Uses the setup its player chose.",
        SetupSource.Debug when member.FromCompanion => "Your companion. Your pairs nearby see it too.",
        SetupSource.Debug when member.FromActor => "An actor of Brio's. Here for as long as it plays, and only on your screen.",
        SetupSource.Debug => "A setup you made on this computer. They see none of it.",
        _ => "Sends no setup, so nothing happens with them.",
    };

    private static Vector4 KindColour(SceneMember member) => member.Source switch
    {
        SetupSource.Pair => Theme.Blue,
        SetupSource.Debug => Theme.Lilac,
        _ => Theme.Muted,
    };

    /// <summary> "You picked Hands off for Mira, on Pairs.", or for everyone else where they have no choices of their own; empty for somebody the user lets as close as anybody. </summary>
    private string PickedFor(SceneMember member)
    {
        if (member.Received is not { Close: < Pairing.PairClose.All and var close } sent)
            return string.Empty;
        var own = sent.Whose.Length == 0 || Pairing.PairRules.IsOwn(Config, plugin.Pairing.Identity, sent.Whose);
        return phrases.Get(125, own ? First(member.Name) : "everyone else", PairPicks.CloseLabels[(int)close], static (a, b) => $"You picked {b} for {a}, on Pairs.");
    }

    /// <summary> What the user has on and this one has not, so nobody wonders why it never happens; empty for nothing. </summary>
    private string OffForThem(SceneMember member, SceneMember? own)
    {
        if (own == null || !Config.Works || member.Source == SetupSource.None)
            return string.Empty;

        // Of somebody just met kisses and hugs from behind are cut on both sides: that is not their choice.
        var (me, them, met) = (own.Runtime.Setup, member.Runtime.Setup, member.Received is { Trust: Trust.Stranger });
        var (hands, kiss) = (me.Holding && !them.Holding, me.Kiss && !them.Kiss && !met);
        var (mine, theirs) = (Together.HugsOf(me) & (met ? ~HugKinds.Behind : ~HugKinds.None), Together.HugsOf(them));
        var hug = mine == HugKinds.None ? 0 : theirs == HugKinds.None ? 1 : (mine & theirs) == HugKinds.None ? 2 : 0;
        var what = hands && hug == 1 && kiss ? "holding hands, hugs and kisses off" : hands && hug == 1 ? "holding hands and hugs off" : hands && kiss ? "holding hands and kisses off"
            : hug == 1 && kiss ? "hugs and kisses off" : hands ? "holding hands off" : hug == 1 ? "hugs off" : kiss ? "kisses off" : hug == 2 ? "other kinds of hugs on than you" : string.Empty;
        // What the user picked for them is no doing of theirs.
        if (what.Length > 0 && PickedFor(member) is { Length: > 0 } picked)
            return picked;
        if (what.Length == 0 && met && me.Kiss)
            return "No kisses with somebody you just met.";
        return what.Length > 0 ? phrases.Get(124, First(member.Name), what, static (a, b) => $"{a} has {b}.") : string.Empty;
    }

    // ---- the tiles ----

    private void DrawNear(SceneMember? own, OverviewSeen? seen)
    {
        if (nearTiles.Count == 0)
        {
            openTile = string.Empty;
            return;
        }

        var scale = Theme.Scale;
        var gap = 6f * scale;
        var min = ImGui.GetCursorScreenPos();
        var wide = ImGui.GetContentRegionAvail().X;
        var across = wide < 320f * scale ? 1 : wide < 690f * scale ? 2 : 3;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(MathF.Floor((wide - gap * (across - 1)) / across), MathF.Round(line * 2f + 13f * scale));
        var list = ImGui.GetWindowDrawList();
        NearTile? opened = null;
        for (var i = 0; i < nearTiles.Count; i++)
        {
            var tile = nearTiles[i];
            var at = min + new Vector2(i % across * (size.X + gap), i / across * (size.Y + gap));
            ImGui.PushID(tile.Key);

            // A companion's body is one click away; asked first, so it is not a click on the tile it lies on.
            var editAt = at + new Vector2(size.X - 32f * scale, 0f);
            var (edits, overEdit) = (tile.Edits, false);
            if (edits)
            {
                ImGui.SetCursorScreenPos(editAt);
                if (ImGui.InvisibleButton("edit", new Vector2(32f * scale, size.Y)))
                {
                    var whose = tile.One!.Name;
                    later = () => GoToCharacter(whose);
                }

                overEdit = ImGui.IsItemHovered();
            }

            ImGui.SetCursorScreenPos(at);
            var pressed = ImGui.InvisibleButton("near", size);
            var (hovered, open) = (ImGui.IsItemHovered(), tile.Home == null && tile.Key == openTile);
            ImGui.PopID();
            if (pressed && tile.Home is { } home)
            {
                if (plugin.Companions is { Full: false } service)
                    later = () => service.AskSummon(home);
            }
            else if (pressed)
            {
                (openTile, open) = open ? (string.Empty, false) : (tile.Key, true);
            }

            if (open)
                opened = tile;
            DrawTile(list, tile, at, size, hovered, open, scale);
            if (edits)
            {
                Ui.IconAt(list, FontAwesomeIcon.UserEdit, editAt + new Vector2(15f * scale, size.Y * 0.5f), Theme.U32(overEdit ? Theme.Text : Theme.Muted));
                EditsSeen?.Add((tile.One!.Name, editAt + new Vector2(15f * scale, size.Y * 0.5f)));
                if (overEdit)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    Ui.Tooltip(CompanionEditWords);
                }
            }

            if (GuideMarks.Active && tile.One is { Source: SetupSource.Pair } pair)
            {
                if (!guidePair)
                    GuideMarks.Rect("overview-paired", at, at + size);
                guidePair = true;

                // A click on it has Sync and Adjust.
                if (!guideEmotes && (pair.Loops || own is { Loops: true }))
                {
                    GuideMarks.Rect("overview-emotes", at, at + size);
                    guideEmotes = true;
                }
            }

            seen?.Tiles.Add(new OverviewSeen.TileSeen(NameOf(tile), tile.Words, at + size * 0.5f, tile.Wrong, tile.Home != null, open));
        }

        if (opened == null)
            openTile = string.Empty;

        var rows = (nearTiles.Count + across - 1) / across;
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(wide, rows * (size.Y + gap) - gap));
        if (homeLeft > 0)
        {
            var more = phrases.Get(125, homeLeft < Numbers.Length ? Numbers[homeLeft] : "more", string.Empty, static (a, _) => a == "more" ? "More at home, on Companions" : $"{a} more at home, on Companions");
            if (QuietLine(FontAwesomeIcon.Home, more, "All your companions."))
                GoTo(Tab.Companions);
        }

        if (opened is { } shown)
            DrawOpenTile(shown, own, seen);
    }

    private string NameOf(in NearTile tile)
        => tile.Home is { } home ? home.Name : tile.Other is { } other ? phrases.Get(126, First(tile.One!.Name), First(other.Name), static (a, b) => $"{a} and {b}") : tile.One!.Name;

    private void DrawTile(ImDrawListPtr list, in NearTile tile, Vector2 min, Vector2 size, bool hovered, bool open, float scale)
    {
        var (max, line) = (min + size, ImGui.GetTextLineHeight());
        list.AddRectFilled(min, max, Theme.U32(hovered || open ? Theme.Raised : Theme.Card), 8f * scale);
        list.AddRect(min, max, Theme.U32(open ? Vector4.Lerp(Theme.Line, Theme.Pink, 0.5f) : Theme.Line), 8f * scale, ImDrawFlags.None, scale);

        var radius = 12f * scale;
        var middle = min + new Vector2(9f * scale + radius, size.Y * 0.5f);
        var fill = hovered || open ? Theme.Raised : Theme.Card;
        if (tile.Home is { } home)
        {
            Face(list, middle, radius, home.Name, Theme.Lilac, fill, faint: true, with: false);
        }
        else
        {
            Face(list, middle, radius, tile.One!.Name, KindColour(tile.One), fill, faint: false, tile.Holds);
            if (tile.Other is { } other)
                Face(list, middle += new Vector2(radius * 1.45f, 0f), radius, other.Name, KindColour(other), fill, faint: false, with: false);
        }

        var x = middle.X + radius + 9f * scale;
        var room = max.X - x - (tile.Home != null ? 26f : tile.Edits ? 32f : 8f) * scale;
        var top = min.Y + (size.Y - line * 2f - 1f * scale) * 0.5f;
        var (name, words) = (NameOf(tile), tile.Words);
        var (shownName, shownWords) = (Ui.Fit(name, room), Ui.Fit(words, room));
        list.AddText(new Vector2(x, top), Theme.U32(tile.Home != null ? Theme.Muted : Theme.Text), shownName);
        list.AddText(new Vector2(x, top + line + scale), Theme.U32(tile.Ink), shownWords);
        if (tile.Home != null)
            Ui.IconAt(list, FontAwesomeIcon.Walking, new Vector2(max.X - 15f * scale, min.Y + size.Y * 0.5f), Theme.U32(hovered ? Theme.Text : Theme.Muted));
        if (!hovered)
            return;

        if (tile.Home != null)
            Ui.Tooltip(plugin.Companions is { Full: true } ? "No more companions can be out at once." : "Appears beside you. Only you and your pairs see it.");
        else if (!ReferenceEquals(shownName, name) || !ReferenceEquals(shownWords, words))
            Ui.Tooltip(phrases.Get(127, name, words, static (a, b) => $"{a}: {b}"));
    }

    /// <summary> Somebody in a small circle: their face as they look, in a ring of the colour of who they are to the user, or the first letter of their name while that is not known.
    /// With one more ring round it while they hold on to the user; faint while they are at home. </summary>
    private void Face(ImDrawListPtr list, Vector2 middle, float radius, string name, Vector4 colour, Vector4 under, bool faint, bool with)
    {
        var scale = Theme.Scale;
        list.AddCircleFilled(middle, radius + 1.5f * scale, Theme.U32(under), 32);
        list.AddCircleFilled(middle, radius, Theme.U32(Vector4.Lerp(under, colour, faint ? 0.14f : 0.28f)), 32);
        var shows = ShowFace(list, middle, radius, name, faint ? 0.5f : 1f, scale);
        if (shows)
            list.AddCircle(middle, radius, Theme.U32(colour, faint ? 0.45f : 1f), 32, 1.6f * scale);
        if (with)
            list.AddCircle(middle, radius + (shows ? 3f : 1.5f) * scale, Theme.U32(Theme.Lilac), 32, 1.5f * scale);
        if (shows)
            return;

        DrawLetter(list, middle, name, Theme.U32(Vector4.Lerp(colour, Theme.Text, faint ? 0f : 0.35f), faint ? 0.6f : 1f));
    }

    /// <summary> Under the tiles, for the one that was clicked: who it is, and what there is to do with them. </summary>
    private void DrawOpenTile(in NearTile tile, SceneMember? own, OverviewSeen? seen)
    {
        if (!Ui.BeginCard("near-open"))
        {
            Ui.EndCard();
            return;
        }

        DrawOnePerson(tile.One!, own, seen);
        if (tile.Other is { } other)
        {
            Ui.RowLine();
            DrawOnePerson(other, own, seen);
        }

        Ui.EndCard();
    }

    private void DrawOnePerson(SceneMember member, SceneMember? own, OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        ImGui.PushID(member.Name);
        var card = seen != null ? new OverviewSeen.PersonSeen { Name = member.Name } : null;
        var frame = ImGui.GetFrameHeight();
        var right = ImGui.GetContentRegionMax().X - frame + 4f * scale;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Ui.Fit(member.Name, MathF.Max(60f * scale, right - 90f * scale)));
        if (RoleShown(member, own) is var (does, word) && word.Length > 0)
        {
            ImGui.SameLine(0f, 8f * scale);
            Ui.Pill(word, RoleColour(does), "What they do.");
            card?.Pills.Add(word);
        }

        ImGui.SameLine(right);
        if (Ui.IconButton("near-more", FontAwesomeIcon.EllipsisH, "More"))
            ImGui.OpenPopup("near-menu");
        if (card != null)
            card.MenuAt = Middle();
        DrawPersonMenu("near-menu", member, own, card);

        var off = OffForThem(member, own);
        Ui.Wrapped(KindTip(member), Theme.Muted);
        if (off.Length > 0)
            Ui.Wrapped(off, Theme.Muted);
        if (card != null)
            (card.Line, card.Off) = (KindTip(member), off);
        DrawButtons(member, own, null, card);
        if (card != null)
            seen!.Open.Add(card);
        ImGui.PopID();
    }

    // ---- what is seldom needed ----

    /// <summary> Behind the dots: who this is, what they have off, their setup where it is the user's to change, and the way out. </summary>
    private void DrawPersonMenu(string id, SceneMember member, SceneMember? own, OverviewSeen.PersonSeen? card)
    {
        var edits = member.FromCompanion || member is { Source: SetupSource.Debug, FromActor: false } && Config.DebugSetups;
        if (card != null)
        {
            (card.Edit, card.Out) = (edits, member.FromCompanion ? DismissLabel : member.FromActor ? string.Empty : "Take out");
            card.Off = OffForThem(member, own);
            card.May = PairOf(member) != null ? MayWords(member) : string.Empty;
        }

        if (!ImGui.BeginPopup(id))
            return;

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 250f * Theme.Scale);
        ImGui.TextColored(Theme.Muted, KindTip(member));
        if (OffForThem(member, own) is { Length: > 0 } off)
            ImGui.TextColored(Theme.Muted, off);
        ImGui.PopTextWrapPos();
        ImGui.Separator();
        if (edits)
        {
            if (ImGui.MenuItem("Edit"))
                GoToCharacter(member.Name);
            if (ImGui.IsItemHovered())
                Ui.Tooltip(member.FromCompanion ? CompanionEditTip : "Its setup. Only on your screen.");
        }

        if (PairOf(member) is { } pair)
        {
            if (ImGui.MenuItem("Pause"))
                later = () => PairPrompts.Pause(plugin, pair.Mine, pair.Identity, null);
            var pauseAt = Middle();
            if (ImGui.IsItemHovered())
                Ui.Tooltip(PairPrompts.PausedWords);
            if (ImGui.MenuItem(MayWords(member)))
                later = () => plugin.OpenPair(pair.Mine, pair.Identity);
            if (card != null)
                (card.PauseAt, card.MayAt) = (pauseAt, Middle());
            if (ImGui.IsItemHovered())
                Ui.Tooltip("How close they may get, their animations, and more.");
        }

        if (!member.FromActor && ImGui.MenuItem(member.FromCompanion ? DismissLabel : "Take out"))
            leaves = member;
        if (!member.FromActor && ImGui.IsItemHovered())
            Ui.Tooltip(member.FromCompanion ? "Sends it away. It keeps its name, look and parts." : "They come back when you bring them back.");
        ImGui.EndPopup();
    }

    private string MayWords(SceneMember member) => phrases.Get(134, First(member.Name), string.Empty, static (a, _) => $"What {a} may do");

    /// <summary> The real pair somebody in the scene is; null for one paired with only while near, a companion and anybody else. </summary>
    private PairLink? PairOf(SceneMember member)
    {
        if (member.Source != SetupSource.Pair || member.FromCompanion || IsMirror(member))
            return null;
        if (member.Slot.IsSet && plugin.Pairing.RealPair(member.Slot.ObjectIndex, member.Slot.GameObjectId) is { } there)
            return there;

        // Not seen by pairing under that number yet: by the name, when only one pair has it.
        PairLink? named = null;
        foreach (var link in Config.Links ?? [])
        {
            if (link.Name != member.Name || !link.IsFor(plugin.Pairing.Identity) || Config.Rests(link))
                continue;
            if (named != null)
                return null;
            named = link;
        }

        return named != null && plugin.Pairing.IsHere(named) ? named : null;
    }

    /// <summary> Who was taken out while the page was drawn: they go after it. </summary>
    private SceneMember? leaves;

    private void TakeOut()
    {
        if (leaves is not { } member)
            return;

        leaves = null;
        if (member.FromCompanion && plugin.Companions != null)
            plugin.Companions.AskDismiss(member.Name);
        else
            plugin.Deformer.Remove(member, byUser: true);
    }

    /// <summary> Who there is nothing to do with: a word each for those who are away, those without Entwine, and those the user took out. </summary>
    private void DrawAside(OverviewSeen? seen)
    {
        DrawNames(nearAway, "Away", FontAwesomeIcon.Walking, "They are back here when they appear.", seen);
        DrawNames(nearNone, "Without Entwine", FontAwesomeIcon.UserSlash, "They send no setup, so nothing happens with them. With Entwine and pairing on you can ask them to pair.", seen);
        TakeOut();
        DrawPaused(seen);

        var deformer = plugin.Deformer;
        if (deformer.LeftOutOfParty.Count == 0)
            return;

        if (leftOutSeen != deformer.LeftOutChanges)
            (leftOutSeen, leftOutWords) = (deformer.LeftOutChanges, $"Taken out: {string.Join(", ", deformer.LeftOutOfParty)}");
        if (seen != null)
            seen.LeftOut = leftOutWords;
        if (QuietLine(FontAwesomeIcon.Undo, leftOutWords, "Click to bring them back."))
            deformer.BringBackParty();
    }

    /// <summary> Whom of those near the user paused, and the way to go on with them: at once for one, and of several the one picked. </summary>
    private void DrawPaused(OverviewSeen? seen)
    {
        var paused = plugin.Pairing.PausedHere;
        if (paused.Count == 0)
            return;

        var names = PausedName(paused[0]);
        for (var i = 1; i < paused.Count; i++)
            names = phrases.Get(135, names, PausedName(paused[i]), static (a, b) => $"{a}, {b}");
        var words = phrases.Get(136, names, string.Empty, static (a, _) => $"Paused: {a}");
        var alone = paused.Count == 1;
        if (QuietLine(FontAwesomeIcon.Pause, words, alone ? "Click to resume. Everything you picked for them is as it was." : "Click to pick who to resume."))
        {
            if (alone)
                Resume(paused[0]);
            else
                ImGui.OpenPopup("paused");
        }

        if (seen != null)
            (seen.Paused, seen.PausedAt) = (words, Middle());
        if (!ImGui.BeginPopup("paused"))
            return;
        foreach (var rule in paused)
        {
            if (ImGui.MenuItem(phrases.Get(137, PausedName(rule), rule.Identity, static (a, b) => $"Resume {a}###{b}")))
                Resume(rule);
        }

        ImGui.EndPopup();
    }

    private string PausedName(PairRule rule) => phrases.Get(138, rule.Identity, string.Empty, static (a, _) => ToolsView.FirstName(a.Split('@')[0]));

    private void Resume(PairRule rule) => later = () => plugin.Pairing.Resume(rule.Mine, rule.Identity);

    private void DrawNames(List<SceneMember> who, string what, FontAwesomeIcon icon, string tip, OverviewSeen? seen)
    {
        if (who.Count == 0)
            return;

        var names = First(who[0].Name);
        for (var i = 1; i < who.Count; i++)
            names = phrases.Get(129, names, First(who[i].Name), static (a, b) => $"{a}, {b}");
        var words = phrases.Get(130, what, names, static (a, b) => $"{a}: {b}");
        seen?.Aside.Add(words);
        ImGui.PushID(what);
        if (QuietLine(icon, words, tip))
            ImGui.OpenPopup("aside");
        if (ImGui.BeginPopup("aside"))
        {
            foreach (var member in who)
            {
                if (ImGui.MenuItem(phrases.Get(131, member.Name, string.Empty, static (a, _) => $"Take out {a}")))
                    leaves = member;
            }

            ImGui.EndPopup();
        }

        ImGui.PopID();
    }

    /// <summary> A line that keeps itself small, with a sign in front; true when it was clicked. </summary>
    private static bool QuietLine(FontAwesomeIcon icon, string words, string tip)
    {
        var (scale, line) = (Theme.Scale, ImGui.GetTextLineHeight());
        var min = ImGui.GetCursorScreenPos();
        var room = ImGui.GetContentRegionAvail().X - 26f * scale;
        var shown = Ui.Fit(words, room);
        ImGui.PushID(words);
        var clicked = ImGui.InvisibleButton("quiet", new Vector2(ImGui.CalcTextSize(shown).X + 26f * scale, line));
        ImGui.PopID();
        var hovered = ImGui.IsItemHovered();
        var ink = Theme.U32(hovered ? Theme.Muted : Theme.Faint);
        var list = ImGui.GetWindowDrawList();
        Ui.IconAt(list, icon, min + new Vector2(11f * scale, line * 0.5f), ink, 0.8f);
        list.AddText(min + new Vector2(23f * scale, 0f), ink, shown);
        if (hovered)
            Ui.Tooltip(ReferenceEquals(shown, words) ? tip : $"{words}\n{tip}");
        return clicked;
    }

    // ---- what somebody asks ----

    /// <summary> Above everything: a pair who would like to play something, with a small moving picture of it, and whoever wants to pair. The toast asks the same, and an answer to one is one to both. </summary>
    private void DrawAsks(OverviewSeen? seen)
    {
        if (plugin.Animations is { Asks: { } asks } stage)
        {
            var left = Math.Clamp((int)MathF.Ceiling(stage.AskLeft), 0, 99);
            var words = asks.Not.Length > 0 ? asks.Not : phrases.Get(132, asks.Who.First, Seconds(left), static (a, b) => $"{a} asks, {b} s left");
            if (DrawAsk("ask-play", asks.Picture.Title, words, asks.Not.Length > 0, "Decline", "Accept", asks, seen) is { } yes)
                later = () => stage.Answer(yes);
        }

        var pairing = plugin.Pairing;
        if (!Config.PairingEnabled || !pairing.Running)
            return;

        // The list is made anew each time it is asked for: a few times a second is enough.
        var time = Environment.TickCount64;
        if (time - requestsAt > 250)
            (requestsAt, requests) = (time, pairing.Requests);
        foreach (var request in requests)
        {
            var sends = request.Auto && AutoPairs.Asks(pairing.Identity, request.Identity);
            var words = sends ? "has Entwine too. Ask them?" : "wants to pair with you";
            ImGui.PushID(request.Identity);
            var answer = DrawAsk("ask-pair", request.Name, words, false, request.Auto ? "Keep away" : "Decline", sends ? "Ask to pair" : "Accept", null, seen);
            ImGui.PopID();
            if (answer is not { } said)
                continue;

            var who = request.Identity;
            (later, requestsAt) = (() => plugin.Prompts.Answer(who, said), 0);
        }
    }

    private List<PairRequest> requests = new();
    private long requestsAt;

    private static readonly string[] Counted = new string[100];

    private static string Seconds(int left) => Counted[left] ??= left.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary> One question: what it is of, who asks, and its two answers. Null while none was given. </summary>
    private bool? DrawAsk(string id, string title, string words, bool wrong, string no, string yes, AnimAsk? asks, OverviewSeen? seen)
    {
        bool? answer = null;
        if (!Ui.BeginCard(id, Theme.Warn))
        {
            Ui.EndCard();
            return null;
        }

        var scale = Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        var (line, frame) = (ImGui.GetTextLineHeight(), ImGui.GetFrameHeight());
        var min = ImGui.GetCursorScreenPos();
        var side = (asks != null ? 52f : 30f) * scale;
        if (asks != null)
        {
            var box = new Vector2(side + 6f * scale, side);
            list.AddRectFilled(min, min + box, Theme.U32(Vector4.Lerp(Theme.Card, Theme.Window, 0.6f)), 6f * scale);
            askPicture.Draw(list, plugin.Portraits, plugin.Animations!, asks.Who.Name, asks.Picture, asks.Mine, asks.Gives, min, box, 1f, 1f, moves: true, animClock, scale);
            side = box.X;
        }
        else
        {
            Face(list, min + new Vector2(side, side) * 0.5f, 13f * scale, title, Theme.Blue, Theme.Card, faint: false, with: false);
        }

        var high = MathF.Max(asks != null ? 52f * scale : 30f * scale, line * 2f + 2f * scale);
        var start = ImGui.GetCursorPos();
        var right = ImGui.GetContentRegionMax().X;
        var (yesWide, noWide) = (Ui.ButtonWidth(yes, FontAwesomeIcon.Check), Ui.ButtonWidth(no, FontAwesomeIcon.Times));
        var room = right - start.X - side - yesWide - noWide - 24f * scale;

        // In a narrow window the answers have a line of their own.
        var under = room < 110f * scale;
        if (under)
            room = right - start.X - side - 10f * scale;
        var top = min.Y + (high - line * 2f - 2f * scale) * 0.5f;
        var (shownTitle, shownWords) = (Ui.Fit(title, room), Ui.Fit(words, room));
        list.AddText(new Vector2(min.X + side + 10f * scale, top), Theme.U32(Theme.Warn), shownTitle);
        list.AddText(new Vector2(min.X + side + 10f * scale, top + line + 2f * scale), Theme.U32(wrong ? Theme.Warn : Theme.Muted), shownWords);
        if ((!ReferenceEquals(shownTitle, title) || !ReferenceEquals(shownWords, words)) && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, min + new Vector2(side + room, high)))
            Ui.Tooltip(phrases.Get(133, title, words, static (a, b) => $"{a}: {b}"));

        ImGui.SetCursorPos(new Vector2(right - yesWide - noWide - 6f * scale, start.Y + (under ? high + 6f * scale : (high - frame) * 0.5f)));
        if (Ui.Button(yes, FontAwesomeIcon.Check, primary: true))
            answer = true;
        var yesAt = Middle();
        ImGui.SameLine(0f, 6f * scale);
        if (Ui.Button(no, FontAwesomeIcon.Times))
            answer = false;
        seen?.Asks.Add(new OverviewSeen.AskSeen(title, words, Middle(), yesAt));
        if (!under)
        {
            ImGui.SetCursorPos(start);
            ImGui.Dummy(new Vector2(right - start.X, high));
        }

        Ui.EndCard();
        return answer;
    }

    // ---- the user's own ----

    /// <summary> The user's own switches in one line: hands, hugs and kisses, what they do in play for adults, and the way to put somebody in. </summary>
    private void DrawSelf(SceneMember? own, OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        var min = ImGui.GetCursorScreenPos();
        var (start, frame) = (ImGui.GetCursorPos(), ImGui.GetFrameHeight());
        var right = ImGui.GetContentRegionMax().X - frame;
        var name = own?.Name ?? Plugin.ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
        if (name.Length > 0)
        {
            var list = ImGui.GetWindowDrawList();
            var setup = Config.SetupFor(name);
            var none = own is { Runtime.NoAdult: true };
            var adult = Config.AdultContent && !none;
            var unset = setup.Role == PlayRole.Unset;
            var does = own is { Present: true } ? Together.Narrowed(setup.Role, own.Runtime) : setup.Role;
            var role = !adult ? string.Empty : unset ? NotPicked : Together.Pill(does);
            var roleWide = adult ? Ui.PillWidth(role) + 4f * scale : 0f;
            var hugs = Together.HugsOf(setup);

            var chips = OwnChipWidth("Hands", FontAwesomeIcon.HandPaper) + OwnChipWidth("Hug", FontAwesomeIcon.UserFriends) + OwnChipWidth("Kiss", FontAwesomeIcon.KissWinkHeart) + 6f * scale;
            var you = 30f * scale + ImGui.CalcTextSize("You").X + 7f * scale;

            // Only while something is off: a sign that puts it back on.
            var undressed = adult && setup.Clothes.Undressed && plugin.Clothes != null;
            if (undressed)
                chips += 3f * scale + OwnChipWidth(string.Empty, FontAwesomeIcon.Tshirt);

            // With little room the plug is only its sign and the number, then the word "You" goes, and then the number.
            var (holds, slim) = (HeldShows(own), 0);
            if (holds)
            {
                var room = right - start.X - chips - 3f * scale - roleWide;
                slim = you + HeldChipWidth(0) <= room ? 0 : 30f * scale + HeldChipWidth(1) <= room ? 1 : 2;
                chips += 3f * scale + HeldChipWidth(slim);
            }

            // With the sign of the clothes as well it can be too much: the role is on Body too.
            var roleShows = adult && !(undressed && 30f * scale + chips + roleWide > right - start.X);
            roleWide = roleShows ? roleWide : 0f;
            if (you + chips + roleWide > right - start.X)
                you = 30f * scale;
            Face(list, min + new Vector2(12f * scale, frame * 0.5f), 10f * scale, name, Theme.Pink, Theme.Window, faint: false, with: false);
            if (you > 31f * scale)
                list.AddText(new Vector2(min.X + 28f * scale, min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(Theme.Muted), "You");
            ImGui.SetCursorPos(new Vector2(start.X + you, start.Y));

            if (OwnChip("Hands", FontAwesomeIcon.HandPaper, setup.Holding, "Your hands take hold of hands that come close.", seen))
                SetOwn(mine => mine.Holding = !mine.Holding);
            GuideMarks.Item("overview-hold");
            ImGui.SameLine(0f, 3f * scale);
            var kinds = hugs switch
            {
                HugKinds.None => "Hug when you stand close, face to face. From behind and Side by side are on Touch.",
                HugKinds.Front => "On: face to face. From behind and Side by side are on Touch.",
                HugKinds.Behind => "On: from behind. The other ways are on Touch.",
                HugKinds.Side => "On: side by side. The other ways are on Touch.",
                HugKinds.Front | HugKinds.Behind => "On: face to face and from behind. Side by side is on Touch.",
                HugKinds.Front | HugKinds.Side => "On: face to face and side by side. From behind is on Touch.",
                HugKinds.Behind | HugKinds.Side => "On: from behind and side by side. Face to face is on Touch.",
                _ => "On: face to face, from behind and side by side.",
            };
            if (OwnChip("Hug", FontAwesomeIcon.UserFriends, hugs != HugKinds.None, kinds, seen))
            {
                SetOwn(mine => HugMemory.Switch(mine, hugs == HugKinds.None));
            }

            GuideMarks.Item("overview-hug");
            ImGui.SameLine(0f, 3f * scale);
            if (OwnChip("Kiss", FontAwesomeIcon.KissWinkHeart, setup.Kiss && !none, none ? "Your body holds hands and hugs. It takes no part in kisses." : "Stand closer than for a hug, face to face, to kiss.", seen, may: !none) && !none)
                SetOwn(mine => mine.Kiss = !mine.Kiss);
            if (holds)
            {
                ImGui.SameLine(0f, 3f * scale);
                DrawHeldChip(slim, seen);
                if (seen != null)
                    seen.OwnGap = right - roleWide - (ImGui.GetItemRectMax().X - min.X + start.X);
            }

            if (undressed)
            {
                ImGui.SameLine(0f, 3f * scale);
                if (OwnChip(string.Empty, FontAwesomeIcon.Tshirt, true, "Get dressed: puts back on what was pulled off.", seen, id: "dress"))
                    plugin.Toasts.Say("Clothes", plugin.Clothes!.DressAgain(), ToastKind.Info, TimeSpan.FromSeconds(3));
            }

            if (roleShows)
            {
                var at = new Vector2(right - roleWide, start.Y);
                ImGui.SetCursorPos(at);
                var hidden = own is { Present: true } && Together.PenisHidden(own.Runtime) && PlayRoles.Gives(setup.Role);
                Ui.Pill(role, hidden ? Theme.Warn : unset ? Theme.Faint : RoleColour(does),
                    hidden ? "Your penis isn't showing on your body, so nothing goes in with it." : unset ? "Pick what you do on Body." : "What you do. Change it on Body.");
                if (ImGui.IsItemHovered())
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (ImGui.IsItemClicked())
                    GoTo(Tab.Body);
                if (seen != null)
                    (seen.Role, seen.RoleAt, seen.RoleWarns) = (role, Middle(), hidden);
            }

            if (holds)
                DrawHeldList(plugin.Cum!, seen);
            if (seen != null)
                seen.Own = name;
        }

        ImGui.SetCursorPos(new Vector2(right, start.Y));
        DrawAddSomeone(plugin.Deformer, seen);
    }

    private static float OwnChipWidth(string label, FontAwesomeIcon icon) => Ui.ChipWidth(label, icon) - 3f * Theme.Scale;

    /// <summary> One of the user's own switches: filled softly while it is on, only its words while it is off. "Wide" and "id" are for one whose words change; without words it is only its sign. </summary>
    private static bool OwnChip(string label, FontAwesomeIcon icon, bool on, string tip, OverviewSeen? seen, bool may = true, float wide = 0f, string? id = null)
    {
        var (scale, frame) = (Theme.Scale, ImGui.GetFrameHeight());
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(wide > 0f ? wide : OwnChipWidth(label, icon), frame);
        var pressed = ImGui.InvisibleButton(id ?? label, size);
        var hovered = ImGui.IsItemHovered();
        var list = ImGui.GetWindowDrawList();
        var inset = new Vector2(0f, MathF.Round(1.5f * scale));
        if (on || hovered && may)
            list.AddRectFilled(min + inset, min + size - inset, Theme.U32(on ? Theme.Pink : Theme.RaisedHover, on ? hovered ? 0.32f : 0.22f : 0.6f), size.Y * 0.5f);
        var text = ImGui.CalcTextSize(label);
        var ink = Theme.U32(on ? Vector4.Lerp(Theme.Pink, Theme.Text, 0.55f) : hovered && may ? Theme.Muted : Theme.Faint);
        if (label.Length == 0)
        {
            Ui.IconAt(list, icon, min + size * 0.5f, ink, 0.9f);
        }
        else
        {
            // In a wider one the sign and the words stand in the middle.
            var from = min.X + (wide > 0f ? (size.X - OwnChipWidth(label, icon)) * 0.5f : 0f);
            var x = min.X + size.X - (from - min.X) - 9f * scale - text.X;
            list.AddText(new Vector2(MathF.Round(x), MathF.Round(min.Y + (frame - text.Y) * 0.5f)), ink, label);
            Ui.IconAt(list, icon, new Vector2((from + 8f * scale + x - 5f * scale) * 0.5f, min.Y + frame * 0.5f), ink, 0.9f);
        }

        if (hovered)
            Ui.Tooltip(tip);
        seen?.Chips.Add((label, on, min + size * 0.5f));
        return pressed;
    }
}
