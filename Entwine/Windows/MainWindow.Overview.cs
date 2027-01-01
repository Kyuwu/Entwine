using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The Overview tab: what the user does now and with whom, as a moving picture where an animation plays, and who else is near as small tiles.
/// Only shows what is going on. The colour of a warning is for what does not get through. </summary>
internal sealed partial class MainWindow
{
    /// <summary> What the large card is about. </summary>
    private enum NowIs
    {
        /// <summary> Nothing of the animations: whoever is near, or nobody. </summary>
        Quiet,
        Waits,
        Plays,

        /// <summary> One ended a moment ago; or it was the last one with whoever is on the card. </summary>
        Ended,
        Before,
    }

    /// <summary> Who is on the large card: a name, empty for the user alone, and what is seen of them. </summary>
    private readonly record struct NowOf(string Name, SceneMember? Member, NowIs Is, AnimPicture? Picture = null, int Mine = 0, bool Gives = true)
    {
        public bool Alone => Name.Length == 0;
    }

    /// <summary> The height of the picture; how long one that ended keeps the card, in seconds, and for how long it does with somebody else holding on to the user meanwhile. </summary>
    private const float PictureHeight = 176f, EndedKeeps = 120f, EndedKeepsAnyway = 10f;

    /// <summary> Who was on the card last: they stay on it while they are near, however others walk about. </summary>
    private string nowWith = string.Empty;

    private void DrawOverviewTab()
    {
        var deformer = plugin.Deformer;
        var seen = OverviewSeenNow;
        StartFigures();
        lock (deformer.Gate)
        {
            var own = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            var now = LookNow(own);
            GatherNear(own, now);
            DrawAsks(seen);

            // The way to a first pair comes first while there is nobody else to show.
            var pairs = HasPairs();
            var first = !pairs && (GuideMarks.Active || now is { Is: NowIs.Quiet, Alone: true } && !nearTiles.Exists(static tile => tile.One != null));
            if (first)
                DrawPairCard(seen);
            DrawNow(now, own, seen);
            DrawNear(own, seen);
            DrawSelf(own, seen);
            DrawAside(seen);
            if (!first)
                DrawBarPair(seen, !pairs || nearTiles.Count == 0 && now.Member == null);
        }

        EndFigures();

        // What a click asks of the animations or of pairing is done once the bodies are let go of: those have work and waits of their own.
        if (later is { } todo)
        {
            later = null;
            todo();
        }
    }

    private Action? later;

    // ---- who it is about ----

    /// <summary> Who the card is about: whom the user plays with, just played with, holds on to, or who stands nearest. </summary>
    private NowOf LookNow(SceneMember? own)
    {
        var (deformer, stage) = (plugin.Deformer, plugin.Animations);
        if (Config.Works && stage is { State: not AnimState.Nothing })
        {
            var shown = stage.Shown;
            var name = shown is { Solo: true } ? string.Empty : stage.With.Name;
            if (name.Length > 0)
                nowWith = name;
            var (mine, gives) = shown != null ? stage.PartIn(shown) : (0, stage.Gives(null));
            return new NowOf(name, name.Length > 0 ? deformer.Find(name) : null, stage.State == AnimState.Playing ? NowIs.Plays : NowIs.Waits, shown, mine, gives);
        }

        var last = Config.Works ? stage?.Last : null;
        var holds = HoldsOn(own);
        if (last != null && stage!.LastAgo < (holds != null && holds.Name != last.With.Name ? EndedKeepsAnyway : EndedKeeps))
        {
            var name = last.With.Name;
            var them = name.Length > 0 ? deformer.Find(name) : null;
            if (name.Length == 0 || them is { Present: true } || them == null && stage.PersonOf(name) != null)
            {
                if (name.Length > 0)
                    nowWith = name;
                return new NowOf(name, them, NowIs.Ended, last.Picture, last.Mine, last.Gives);
            }
        }

        var who = holds ?? Nearest(own);
        if (who != null)
            nowWith = who.Name;
        var called = who?.Name ?? string.Empty;
        return last != null && last.With.Name == called ? new NowOf(called, who, NowIs.Before, last.Picture, last.Mine, last.Gives) : new NowOf(called, who, NowIs.Quiet);
    }

    /// <summary> Who the user is in, or the other way round; else who they hug or hold hands with; null for nobody. Of several the one that was on the card. </summary>
    private SceneMember? HoldsOn(SceneMember? own)
    {
        if (own is not { Present: true } || !Config.Works)
            return null;

        SceneMember? best = null;
        var most = 0;
        foreach (var other in plugin.Deformer.Scene)
        {
            if (ReferenceEquals(other, own) || !other.Present || other.Source == SetupSource.None)
                continue;
            var (me, them) = (own.Runtime, other.Runtime);
            var much = Config.AdultContent && Together.Inside(me, them, out _) != null ? 6 : Together.Hug(me, them) == TogetherNow.Now ? 4 : Together.HoldHands(me, them) == TogetherNow.Now ? 2 : 0;
            if (much == 0)
                continue;
            much += other.Name == nowWith ? 1 : 0;
            if (much > most)
                (best, most) = (other, much);
        }

        return best;
    }

    /// <summary> Who was on the card, while they are there; else who stands nearest, and rather somebody who is not busy with another one. </summary>
    private SceneMember? Nearest(SceneMember? own)
    {
        SceneMember? best = null;
        var least = float.PositiveInfinity;
        foreach (var other in plugin.Deformer.Scene)
        {
            if (ReferenceEquals(other, own) || !other.Present || other.Source == SetupSource.None)
                continue;
            if (other.Name == nowWith)
                return other;
            var far = own != null ? Together.Apart(own.Runtime, other.Runtime) : float.PositiveInfinity;
            far = (float.IsFinite(far) ? far : 1000f) + (CoupleOf(other.Name) != null ? 2000f : 0f);
            if (best == null || far < least)
                (best, least) = (other, far);
        }

        return best;
    }

    /// <summary> What this one plays with another who is not the user; null for nothing. </summary>
    private AnimCouple? CoupleOf(string name)
    {
        if (plugin.Animations?.Couples is not { Count: > 0 } couples)
            return null;

        for (var i = 0; i < couples.Count; i++)
        {
            if (couples[i] is var couple && (couple.One == name || couple.Other == name))
                return couple;
        }

        return null;
    }

    // ---- the large card ----

    /// <summary> What goes on with whoever is on the card: a sign, the words, and how far in, below 0 for no bar. </summary>
    private readonly List<(FontAwesomeIcon Icon, string Words, float Bar)> goesOn = new();

    /// <summary> The guide has its pair, and its Sync, on the large card; else it points at a tile. </summary>
    private bool guidePair, guideEmotes;

    /// <summary> There was nothing under the top of the card: it ends there, and its lower corners are round. </summary>
    private bool nowBare;

    private void DrawNow(in NowOf now, SceneMember? own, OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        var outside = ImGui.GetWindowDrawList();
        var (seenMin, seenMax) = (outside.GetClipRectMin(), outside.GetClipRectMax());
        var marked = GuideMarks.Active && now.Member is { Source: SetupSource.Pair };
        (guidePair, guideEmotes) = (marked, false);
        if (!Ui.BeginCard("now", null, marked ? "overview-paired" : null))
        {
            // Out of view: as high as it was.
            Ui.EndCard();
            return;
        }

        var list = ImGui.GetWindowDrawList();
        var (min, wide) = (ImGui.GetWindowPos(), ImGui.GetWindowSize().X);
        var (line, frame) = (ImGui.GetTextLineHeight(), ImGui.GetFrameHeight());
        var pad = 13f * scale;
        GoesOn(now, own);
        var pictured = now.Picture != null;
        var top = 10f * scale;
        var under = top + line * NameSize + 2f * scale;
        var each = line + 5f * scale;
        var high = pictured ? PictureHeight * scale : under + line + 8f * scale + (goesOn.Count > 0 ? 3f * scale + goesOn.Count * each : 0f);
        var lit = now.Is == NowIs.Plays || !pictured && goesOn.Count > 0;

        var from = Vector2.Max(min, seenMin);
        var to = Vector2.Min(min + new Vector2(wide, high), seenMax);
        var clipped = to.X > from.X && to.Y > from.Y;
        if (clipped)
        {
            list.PushClipRect(from, to, false);
            var (left, right) = (min + new Vector2(scale), min + new Vector2(wide - scale, high));
            if (lit)
                Ui.GradientFill(list, left, right, 7f * scale, Vector4.Lerp(Theme.Card, Theme.Pink, 0.17f), Vector4.Lerp(Theme.Card, Theme.Blue, 0.17f), low: nowBare);
            else if (pictured)
                Ui.GradientFill(list, left, right, 7f * scale, Vector4.Lerp(Theme.Card, Theme.Window, 0.35f), Vector4.Lerp(Theme.Card, Theme.Window, 0.35f), low: nowBare);
        }

        // The figures stand a bit to the right of the middle: what goes on is said at the left of them.
        var there = false;
        if (now.Picture is { } picture && clipped)
        {
            var room = new Vector2(MathF.Min(wide * 0.62f, 300f * scale), high - 8f * scale);
            there = nowPicture.Draw(list, plugin.Portraits, plugin.Animations!, now.Name, picture, now.Mine, now.Gives, min + new Vector2(wide * 0.53f - room.X * 0.5f, 5f * scale), room,
                now.Is switch { NowIs.Plays => 1f, NowIs.Waits => 0.75f, _ => 0.3f }, now.Is == NowIs.Waits ? 0.3f : 1f, now.Is is NowIs.Plays or NowIs.Waits, animClock, scale);
        }

        // At the right: what they do, and what else there is to do with them.
        var right0 = wide - 8f * scale;
        var card = seen?.Now;
        if (now.Member != null)
        {
            right0 -= frame;
            ImGui.SetCursorPos(new Vector2(right0, 7f * scale));
            if (Ui.IconButton("now-more", FontAwesomeIcon.EllipsisH, "More"))
                ImGui.OpenPopup("now-menu");
            if (card != null)
                card.MenuAt = Middle();
            DrawPersonMenu("now-menu", now.Member, own, card);
            if (now.Member.FromCompanion)
            {
                right0 -= frame;
                ImGui.SetCursorPos(new Vector2(right0, 7f * scale));
                if (Ui.IconButton("now-edit", FontAwesomeIcon.UserEdit, CompanionEditWords))
                {
                    var whose = now.Member.Name;
                    later = () => GoToCharacter(whose);
                }

                EditsSeen?.Add((now.Member.Name, Middle()));
            }
        }

        if (now.Member is { } person && RoleShown(person, own) is var (does, word) && word.Length > 0)
        {
            right0 -= Ui.PillWidth(word) + 2f * scale;
            Ui.PillAt(list, min + new Vector2(right0, 7f * scale + frame * 0.5f), word, RoleColour(does));
            card?.Pills.Add(word);
        }

        // Who, and what of.
        var name = now.Alone ? "Just you" : now.Name;
        var (words, ink) = NowWords(now, own);
        var size = ImGui.GetFontSize() * NameSize;
        var nameRoom = right0 - pad - 8f * scale;
        var shownName = Ui.Fit(name, nameRoom / NameSize);
        list.AddText(ImGui.GetFont(), size, new Vector2(MathF.Round(min.X + pad), MathF.Round(min.Y + top)), Theme.U32(Theme.Text), shownName);
        // Beside figures that are lit the words end before them.
        var wordsRoom = pictured && now.Is is NowIs.Plays or NowIs.Waits ? wide * 0.44f - pad : wide - pad * 2f - (under < 7f * scale + frame ? wide - right0 : 0f);
        var shownWords = Ui.Fit(words, wordsRoom);
        var wordsAt = min + new Vector2(pad, under);
        list.AddText(wordsAt, Theme.U32(ink), shownWords);
        if ((!ReferenceEquals(shownWords, words) || !ReferenceEquals(shownName, name)) && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min + new Vector2(pad, top), wordsAt + new Vector2(wordsRoom, line)))
            Ui.Tooltip(ReferenceEquals(shownName, name) ? words : name);

        var y = pictured ? high - 9f * scale - goesOn.Count * each : under + line + 7f * scale;
        foreach (var (icon, what, bar) in goesOn)
        {
            var middle = min + new Vector2(pad + 6f * scale, y + line * 0.5f);
            Ui.IconAt(list, icon, middle, Theme.U32(Theme.Pink), 0.85f);
            list.AddText(new Vector2(min.X + pad + 18f * scale, min.Y + y), Theme.U32(Vector4.Lerp(Theme.Lilac, Theme.Text, 0.35f)), what);
            if (bar >= 0f)
            {
                ImGui.SetCursorPos(new Vector2(pad + 28f * scale + ImGui.CalcTextSize(what).X, y + (line - 6f * scale) * 0.5f));
                Ui.LinkBar(bar, 54f * scale);
            }

            card?.On.Add(what);
            y += each;
        }

        if (clipped)
            list.PopClipRect();

        // Over the picture of one that is over: the same once more.
        if (now is { Is: NowIs.Ended or NowIs.Before, Picture.Tile: not null })
        {
            var stage = plugin.Animations!;
            var not = stage.WhyNotAgain;
            var button = Ui.ButtonWidth(AgainLabel, FontAwesomeIcon.Play) + 12f * scale;
            ImGui.SetCursorPos(new Vector2(MathF.Round(wide * 0.53f - button * 0.5f), MathF.Round((high - frame) * 0.5f)));
            ImGui.BeginDisabled(not.Length > 0);
            var tip = not.Length > 0 ? not : stage.Last is { With: { Joins: AnimJoins.SaysYes } pal } ? phrases.Get(100, now.Picture.Title, pal.First, static (a, b) => $"{a}. {b} is asked again.")
                : now.Picture.Title;
            if (Ui.Button(AgainLabel, FontAwesomeIcon.Play, primary: not.Length == 0, width: button, tooltip: tip) && not.Length == 0)
                later = stage.Again;
            ImGui.EndDisabled();
            card?.Saw(AgainLabel, not.Length == 0);
        }

        var below = high + 8f * scale;
        ImGui.SetCursorPos(new Vector2(10f * scale, below));
        DrawButtons(now.Member, own, now, card);
        nowBare = ImGui.GetCursorPosY() < below + 1f;
        if (nowBare)
        {
            // Nothing to press: the card ends with its top.
            ImGui.SetCursorPos(new Vector2(0f, high - 9f * scale));
            ImGui.Dummy(new Vector2(1f, 0f));
        }

        if (card != null)
            (card.Name, card.Line, card.Picture, card.PictureThere, card.Height) = (name, words, now.Picture?.Title ?? string.Empty, there, ImGui.GetCursorPosY());
        Ui.EndCard();
    }

    private const string AgainLabel = "Play again";

    /// <summary> The name on the card, against the other words. </summary>
    private const float NameSize = 1.22f;

    private static Vector2 Middle() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;

    /// <summary> Under the name: what plays, what is waited for, how the last one ended, or what they do. </summary>
    private (string Words, Vector4 Ink) NowWords(in NowOf now, SceneMember? own)
    {
        if (!Config.Works)
            return (Config.OffWords, Theme.Muted);
        if (own is not { Present: true })
            return ("Your character is not here right now.", Theme.Muted);

        var stage = plugin.Animations;
        if (now.Is is not (NowIs.Plays or NowIs.Waits) && stage?.Refused is { Length: > 0 } not)
            return (not, Theme.Warn);

        var title = now.Picture?.Title ?? string.Empty;
        switch (now.Is)
        {
            case NowIs.Plays:
                return (title.Length > 0 ? title : stage!.Words, Theme.Lilac);
            case NowIs.Waits:
                return (title.Length > 0 ? phrases.Get(101, title, stage!.Words, static (a, b) => $"{a}: {char.ToLowerInvariant(b[0])}{b[1..]}") : stage!.Words, Theme.Lilac);
            case NowIs.Ended:
                return (stage!.Last!.Why is { Length: > 0 } why ? phrases.Get(102, title, why, static (a, b) => $"{a} ended: {b}") : phrases.Get(103, title, string.Empty, static (a, _) => $"{a} stopped"), Theme.Muted);
        }

        if (now.Member is { } them)
        {
            var (words, ink, _) = Doing(them, own, alone: true);
            return (words, ink);
        }

        // Alone, what the user holds is said in the place of that nothing goes on.
        if (HeldShows(own) && HeldLoads() is > 0f and var loads)
            return (HeldWords.You(loads), Theme.Lilac);
        return (nearNone.Count > 0 || nearTiles.Count > 0 ? "Nothing going on." : "Nobody else is near.", Theme.Muted);
    }

    /// <summary> What goes on between the user and whoever is on the card; and where the user is alone, what they do with themself. </summary>
    private void GoesOn(in NowOf now, SceneMember? own)
    {
        goesOn.Clear();
        if (!Config.Works || own is not { Present: true })
            return;

        var me = own.Runtime;
        if (now.Member is not { Present: true } other)
        {
            if (now.Alone && Config.AdultContent && !me.NoAdult && plugin.Intimate is { Status: { Running: true, With.Length: 0 } })
                goesOn.Add((FontAwesomeIcon.Heart, "solo", -1f));
            return;
        }

        var them = other.Runtime;
        var first = First(other.Name);
        if (Together.HoldHands(me, them) == TogetherNow.Now)
            goesOn.Add((FontAwesomeIcon.HandPaper, "holding hands", -1f));
        if (Together.Hug(me, them) == TogetherNow.Now)
            goesOn.Add((FontAwesomeIcon.UserFriends, me.HugWay switch
            {
                HugWay.Behind => phrases.Get(104, first, string.Empty, static (a, _) => $"holding {a} from behind"),
                HugWay.Held => phrases.Get(105, first, string.Empty, static (a, _) => $"held by {a}"),
                HugWay.Side => phrases.Get(106, first, string.Empty, static (a, _) => $"an arm round {a}"),
                _ => "hugging",
            }, -1f));
        if (ReferenceEquals(me.KissPartner, them) && me.KissWeight > 0.01f)
            goesOn.Add((FontAwesomeIcon.KissWinkHeart, "kissing", -1f));
        if (Config.AdultContent && !me.NoAdult && InLately(me, other, out var mine, out var plug))
            goesOn.Add((FontAwesomeIcon.Heart, mine ? phrases.Get(107, first, string.Empty, static (a, _) => $"you are in {a}") : phrases.Get(108, first, string.Empty, static (a, _) => $"{a} is in you"),
                plug != null && Words.IsInside(plug) ? plug.DepthFraction : 0f));
        if (goesOn.Count == 0 && Touches(me, them))
            goesOn.Add((FontAwesomeIcon.HandPaper, phrases.Get(109, first, string.Empty, static (a, _) => $"touching {a}"), -1f));
        else if (goesOn.Count == 0 && Touches(them, me))
            goesOn.Add((FontAwesomeIcon.HandPaper, phrases.Get(110, first, string.Empty, static (a, _) => $"{a} touches you"), -1f));
    }

    private static bool Touches(Member one, Member other)
    {
        foreach (var hand in one.Hands)
        {
            if (Words.IsTouching(hand) && ReferenceEquals(hand.Spot!.Owner, other))
                return true;
        }

        return false;
    }

    /// <summary> What somebody does, for the pill beside their name; without a word where that is not to be said, as with adult content off on one side. </summary>
    private (PlayRole Does, string Word) RoleShown(SceneMember member, SceneMember? own)
    {
        var pair = member.Source == SetupSource.Pair;
        var them = member.Runtime;
        if (!Config.AdultContent || own is { Runtime.NoAdult: true } || member.Source == SetupSource.None || pair && !them.Setup.Adult || IsMirror(member) || them.NoAdult)
            return (PlayRole.Unset, string.Empty);

        var role = Together.RoleOf(them.Setup, pair);
        var does = member.Present ? Together.Narrowed(role, them) : role;
        return (does, Together.Pill(does));
    }

    /// <summary> It is a companion of one of the user's pairs. </summary>
    private bool IsMirror(SceneMember member) => member.Source == SetupSource.Pair && plugin.Companions?.OwnerOfMirror(member.Name) is { Length: > 0 };

    // ---- the buttons under it ----

    /// <summary> What there is to do with somebody, in one line, what came of it at its right, and under that why nothing goes in and the arrows of Adjust. The same on the large card, where the
    /// animation is ended as well, and for whoever's tile is open. </summary>
    private void DrawButtons(SceneMember? member, SceneMember? own, in NowOf? on, OverviewSeen.PersonSeen? card)
    {
        var scale = Theme.Scale;
        var stage = plugin.Animations;
        var live = Config.Works && own is { Present: true };
        var start = ImGui.GetCursorPos();
        var right = ImGui.GetWindowSize().X - 10f * scale;
        var (gap, any) = (5f * scale, false);
        var rowTop = ImGui.GetCursorScreenPos();

        void Next()
        {
            if (any)
                ImGui.SameLine(0f, gap);
            any = true;
        }

        var goes = on is { Is: NowIs.Plays or NowIs.Waits } && live;
        if (goes)
        {
            Next();
            var label = on!.Value.Is == NowIs.Plays ? "Stop" : "Cancel";
            if (Ui.Button(label, label == "Stop" ? FontAwesomeIcon.Stop : FontAwesomeIcon.Times))
                later = stage!.Stop;
            card?.Saw(label);
        }

        var tools = member is { Present: true } && member.Source != SetupSource.None && live ? PartsEditor.ToolsFor?.Invoke(member.Name) ?? plugin.Tools.ViewOf(plugin.Tools.Who(member.Name)) : null;
        var row = PartsEditor.InStepSeenFor is null || PartsEditor.InStepSeenFor == member?.Name ? PartsEditor.InStepSeen : null;
        if (!goes && live && stage != null && (on is { Alone: true } || member is { Present: true } && stage.PersonOf(member.Name) != null))
        {
            var not = on is { Alone: true } ? string.Empty : stage.WhyNotWith(stage.PersonOf(member!.Name)!.Value);
            Next();
            var label = on is { Is: NowIs.Ended } ? "Another" : "Animation";
            ImGui.BeginDisabled(not.Length > 0);
            if (Ui.Button(label, FontAwesomeIcon.Film, tooltip: not.Length > 0 ? not : on is { Alone: true } ? "Pick one on Animations." : EndsOther(member!, stage)) && not.Length == 0)
            {
                var who = on is { Alone: true } ? string.Empty : member!.Name;
                later = () => GoToAnimations(who);
            }

            ImGui.EndDisabled();
            card?.Saw(label, not.Length == 0);
        }

        if (tools != null)
            DrawTools(tools, own!, member!, Next, row, card);

        if (goes && on is { Is: NowIs.Plays, Alone: false } && !(on.Value.Picture is { Solo: true }))
        {
            Next();
            if (Ui.IconButton("swap", FontAwesomeIcon.ExchangeAlt, "Swap: you two change parts."))
                later = stage!.Swap;
            card?.Saw("Swap");
        }

        if (tools != null)
            DrawStory(tools, any ? ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + 10f * scale : start.X, right, rowTop, row, card);
        if (!any)
            ImGui.SetCursorPos(start);
        if (member != null && live)
        {
            DrawTrouble(member, own!, on != null, card);
            if (tools is { NudgesOpen: true, LineUp.On: true })
                DrawArrows(member, tools, right, row);
        }
    }

    /// <summary> What a click on Animation does besides: picking somebody else ends what plays. </summary>
    private string EndsOther(SceneMember member, IAnimStage stage)
        => stage.State != AnimState.Nothing && stage.With.Name != member.Name && stage.Now is not { Solo: true }
            ? phrases.Get(111, First(member.Name), string.Empty, static (a, _) => $"Pick one to play with {a}. What you play now ends.")
            : phrases.Get(112, First(member.Name), string.Empty, static (a, _) => $"Pick one to play with {a}.");

    /// <summary> To the Animations tab, with this one picked; nobody given leaves who is picked. </summary>
    private void GoToAnimations(string name)
    {
        if (plugin.Animations is { } stage)
        {
            // It is about the user, also when a companion still has their place there.
            stage.PickLead(AnimPerson.Nobody);
            if (stage.PersonOf(name) is { } person && (stage.With.Name != person.Name || stage.With.Pair != person.Pair))
                stage.Pick(person);
        }

        GoTo(Tab.Animations);
    }

    /// <summary> Sync and Adjust, while either of the two loops or Adjust is on; in an animation of Entwine's own there is nothing to bring in step. They do what they do on the intimate menu. </summary>
    private void DrawTools(ToolsView tools, SceneMember own, SceneMember member, Action next, PartsEditor.InStepRowSeen? seen, OverviewSeen.PersonSeen? card)
    {
        var line = tools.LineUp;
        if (!(line.On || line.InAnimation || tools.SyncLit || tools.MaySync || tools.ToolNote.Length > 0 || own.Loops || member.Loops))
            return;

        if (seen != null)
            seen.Drawn = true;
        if (!line.InAnimation)
        {
            // As wide lit as not, so nothing moves.
            var wide = MathF.Max(Ui.ButtonWidth("Sync", FontAwesomeIcon.SyncAlt), Ui.ButtonWidth("Synced", FontAwesomeIcon.Check));
            next();
            ImGui.BeginDisabled(!tools.MaySync);
            var synced = Ui.Button(tools.SyncLit ? "Synced###card-sync" : "Sync###card-sync", tools.SyncLit ? FontAwesomeIcon.Check : FontAwesomeIcon.SyncAlt, primary: tools.SyncLit && tools.MaySync, width: wide,
                tooltip: tools.SyncTip.Length > 0 ? tools.SyncTip : ToolsView.SyncWords);
            ImGui.EndDisabled();
            GuideMarks.Item("overview-emotes");
            guideEmotes = true;
            if (seen != null)
                (seen.SyncX, seen.SyncAt, seen.SyncLit, seen.SyncPressable) = (ImGui.GetItemRectMin().X, Middle(), tools.SyncLit, tools.MaySync);
            card?.Saw(tools.SyncLit ? "Synced" : "Sync", tools.MaySync);
            if (synced && tools.MaySync)
                tools.Sync?.Invoke();
        }

        var open = line.On && tools.NudgesOpen;
        var may = line.May || line.On;
        var width = MathF.Max(Ui.ButtonWidth("Adjust", FontAwesomeIcon.ArrowsAlt), Ui.ButtonWidth("Done", FontAwesomeIcon.Check));
        next();
        ImGui.BeginDisabled(!may);
        var pressed = Ui.Button(open ? "Done###card-lineup" : "Adjust###card-lineup", open ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowsAlt, primary: open && may, width: width,
            tooltip: open ? line.InAnimation || !line.AtReal ? "Shuts the arrows. What you moved stays." : "Shuts the arrows." : line.ButtonTip());
        ImGui.EndDisabled();
        if (seen != null)
            (seen.LineUpX, seen.LineUpAt, seen.LineUpLit, seen.LineUpPressable, seen.NudgesShown) = (ImGui.GetItemRectMin().X, Middle(), line.On, may, open);
        card?.Saw(open ? "Done" : "Adjust", may);
        if (pressed && may)
            tools.OpenAdjust();
    }

    /// <summary> At the right of the buttons: what a press of theirs did, here or on the other screen, or who was moved and how far. </summary>
    private static void DrawStory(ToolsView tools, float from, float right, Vector2 rowTop, PartsEditor.InStepRowSeen? seen, OverviewSeen.PersonSeen? card)
    {
        var line = tools.LineUp;
        var open = line.On && tools.NudgesOpen;

        // Open, the numbers say it all: then it is said who sees them. An animation keeps what was set also while its arrows are shut.
        var moved = !open && (line.On || line.InAnimation && !line.AtReal);
        var said = tools.ToolNote.Length > 0 ? tools.ToolNote : moved ? line.Story() : open ? line.Reach() : string.Empty;
        if (seen != null)
            seen.Status = seen.AdjustStatus = said;
        if (card != null)
            card.Story = said;
        if (said.Length == 0 || right - from < 40f * Theme.Scale)
            return;

        var shown = Ui.Fit(said, right - from);
        var size = ImGui.CalcTextSize(shown);
        var at = new Vector2(ImGui.GetWindowPos().X + right - size.X, rowTop.Y + (ImGui.GetFrameHeight() - size.Y) * 0.5f);
        ImGui.GetWindowDrawList().AddText(at, Theme.U32(moved && tools.ToolNote.Length == 0 ? Theme.Lilac : Theme.Muted), shown);
        if (!ReferenceEquals(shown, said) && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at + size))
            Ui.Tooltip(said);
    }

    /// <summary> The arrows of Adjust, under the buttons that opened them. </summary>
    private void DrawArrows(SceneMember member, ToolsView tools, float right, PartsEditor.InStepRowSeen? seen)
    {
        if (!cardNudges.TryGetValue(member.Name, out var nudges))
            cardNudges[member.Name] = nudges = new LineUpNudges();
        var inset = 10f * Theme.Scale - ImGui.GetCursorPosX();
        if (inset != 0f)
            ImGui.Indent(inset);
        nudges.Draw(tools.LineUp, right - ImGui.GetCursorPosX(), wide: true);
        if (inset != 0f)
            ImGui.Unindent(inset);
        if (seen == null)
            return;

        (seen.NudgeAt, seen.HalfTurnAt, seen.ExactAt, seen.ResetAt) = ((Vector2[])nudges.NudgeAt.Clone(), nudges.HalfTurnAt, nudges.ExactAt, nudges.ResetAt);
        (seen.WhoAt, seen.WhoEnds, seen.BesideBegins) = ((Vector2[])nudges.WhoAt.Clone(), nudges.WhoEnds, nudges.BesideBegins);
    }

    /// <summary> Why nothing goes in between the user and this one, with the button that mends it when the user can. On the large card (<paramref name="tries"/>) only while the two are at it: two who
    /// only stand and talk, or hug, are not trying. Whoever opens a tile wants to know, however far that one is. </summary>
    private void DrawTrouble(SceneMember member, SceneMember own, bool tries, OverviewSeen.PersonSeen? card)
    {
        var (me, them) = (own.Runtime, member.Runtime);
        if (!Config.AdultContent || me.NoAdult || !member.Present || member.Source == SetupSource.None || IsMirror(member) || tries && !AreTrying(own, member))
            return;

        var lately = InLately(me, member, out _, out var inside);
        if (inside != null)
            return;

        var pair = member.Source == SetupSource.Pair;
        var why = Together.WhyNot(me, them, pair ? them.Setup.Adult : Config.AdultContent, pair, plugin.Deformer.MayLink(own, member), tries ? Together.Apart(me, them) : MathF.Min(Together.Apart(me, them), Together.WhyNotWithin));
        if (why == WhyNotIn.None || why is WhyNotIn.TurnedAway or WhyNotIn.TooFar && (lately || !AreTrying(own, member)))
            return;

        var scale = Theme.Scale;
        var words = WhyWords(why, member, First(member.Name));
        var button = Together.FixedByMyRole(why) ? "Change mine" : why == WhyNotIn.NotWithThem ? "Change" : null;
        var right = ImGui.GetWindowSize().X - 10f * scale;
        var wide = button != null ? Ui.ButtonWidth(button) : 0f;
        if (card != null)
            (card.Why, card.WhyButton) = (words, button ?? string.Empty);

        ImGui.SetCursorPosX(13f * scale);
        ImGui.PushTextWrapPos(right - (button != null ? wide + 8f * scale : 0f));
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(why is WhyNotIn.TurnedAway or WhyNotIn.TooFar ? Theme.Muted : Theme.Warn, words);
        ImGui.PopTextWrapPos();
        if (button == null)
            return;

        ImGui.SameLine(right - wide);
        if (!Ui.Button(button, tooltip: why == WhyNotIn.NotWithThem ? "Who your hands and parts work with: on General." : "What you do: on Body."))
            return;
        if (why == WhyNotIn.NotWithThem)
            plugin.OpenSettings(SettingsWindow.Page.General);
        else
            GoTo(Tab.Body);
    }

    // ---- the moving picture ----

    private readonly MovingPicture nowPicture = new(), askPicture = new();

    /// <summary> One place that shows a moving picture, of whatever it is given: made aside when it is given another one. One that stands still is worked out once. </summary>
    private sealed class MovingPicture
    {
        private object? of;
        private AnimFigure figure = new();
        private (float Lit, float There, bool Gives, int Mine, Vector4 Blue) looks;

        /// <summary> The bones were made for how it looks now; not while the people are shown as themselves. </summary>
        private bool bones;

        /// <param name="lit"> How bright the two are, and <paramref name="there"/> the other one, who has not come yet. </param>
        /// <returns> False while there is nothing to draw yet. </returns>
        public bool Draw(ImDrawListPtr list, Portraits.IBodyPictures? pictures, IAnimStage stage, string who, AnimPicture picture, int mine, bool gives, Vector2 min, Vector2 room, float lit, float there, bool moves, float clock, float scale)
        {
            if (!ReferenceEquals(of, picture.Key))
            {
                pictures?.Drop(figure.Themselves);
                (of, figure, bones) = (picture.Key, new AnimFigure(), false);
            }

            if (stage.Preview(picture) is { Count: > 0 } clips)
                figure.Take(clips, picture.OwnSpots, picture.Place);
            if (figure.View is not { } view)
                return false;

            // Only laid out: a figure made now would keep the colours nobody can see.
            if (Ui.Unseen)
                return true;

            var now = (lit, there, gives, mine, Theme.Blue);
            var due = moves || figure.Made < 0 || figure.There < 1f || figure.Room != room || looks != now;
            if (due)
            {
                figure.There = figure.Made < 0 ? 0.25f : MathF.Min(1f, figure.There + ImGui.GetIO().DeltaTime / FigureFade);
                (figure.Made, figure.Room, looks) = (ImGui.GetFrameCount(), room, now);
            }

            if (DrawThemselves(list, pictures, figure.Themselves, Themselves(pictures, stage, picture, who), min, room, due || figure.Themselves.Comes, moves ? clock : 0f, Lights(gives, mine, false, lit, there), scale))
            {
                bones = false;
                return true;
            }

            if (due || !bones)
            {
                var bright = lit * figure.There;
                Figures.Make(figure.Shape, view, moves ? clock : 0f, room, scale, new FigureLook(Vector4.Lerp(Theme.Card, Ui.RoleColour(gives ? 1 : 2), bright),
                    Vector4.Lerp(Theme.Card, Ui.RoleColour(gives ? 2 : 1), bright * there), Vector4.Lerp(Theme.Card, Vector4.Lerp(Theme.Muted, Theme.Blue, 0.2f), 0.38f * bright), mine));
                bones = true;
            }

            figure.Shape.Draw(list, min, room);
            return true;
        }
    }
}
