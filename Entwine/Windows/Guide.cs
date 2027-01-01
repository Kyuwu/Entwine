using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> Where things are on screen, for the guide to point at: the windows note the place of a switch or a panel under a name while they draw it. </summary>
internal static class GuideMarks
{
    private readonly record struct Mark(Vector2 Min, Vector2 Max, int Frame);

    private static readonly Dictionary<string, Mark> Marks = new(StringComparer.Ordinal);

    /// <summary> True while the guide is open. </summary>
    public static bool Active { get; set; }

    private static string? scrollTo;
    private static int scrollFrames;

    /// <summary> Asks the window that draws this name to scroll to it, over its next few frames. </summary>
    public static void ScrollTo(string key) => (scrollTo, scrollFrames) = (key, 10);

    /// <summary> Drops a scroll nobody took: left standing it would move a page much later, by itself. </summary>
    public static void ForgetScroll() => scrollTo = null;

    /// <summary> The guide asks for this name just now: what hides it opens. </summary>
    public static bool Scrolls(string key) => Active && scrollTo == key;

    /// <summary> True for a few frames after the guide asked for this name to be brought into view: the window scrolls to where it is about to draw it. </summary>
    public static bool TakeScroll(string key)
    {
        if (!Active || scrollTo != key)
            return false;

        if (--scrollFrames <= 0)
            scrollTo = null;
        return true;
    }

    /// <summary> A row of the window being drawn, from where it began to the right edge and the bottom of the item drawn last. </summary>
    public static void Row(string key, Vector2 top)
    {
        if (Active)
            Rect(key, top, new Vector2(ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X, ImGui.GetItemRectMax().Y));
    }

    /// <summary> The item drawn last, under a name. </summary>
    public static void Item(string key)
    {
        if (Active)
            Rect(key, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary> A place in the window being drawn, as much of it as that window shows. </summary>
    public static void Rect(string key, Vector2 min, Vector2 max)
    {
        if (!Active)
            return;

        var list = ImGui.GetWindowDrawList();
        Clipped(key, min, max, list.GetClipRectMin(), list.GetClipRectMax());
    }

    /// <summary> A place, as much of it as lies within what can be seen. </summary>
    public static void Clipped(string key, Vector2 min, Vector2 max, Vector2 seenMin, Vector2 seenMax)
    {
        if (!Active || Ui.Unseen)
            return;

        var from = Vector2.Max(min, seenMin);
        var to = Vector2.Min(max, seenMax);
        if (to.X - from.X < 4f || to.Y - from.Y < 4f)
            return;

        Marks[key] = new Mark(from, to, ImGui.GetFrameCount());
    }

    /// <summary> Where a name was drawn this frame or the one before; false when it is not on screen. </summary>
    public static bool TryGet(string key, out Vector2 min, out Vector2 max)
    {
        if (Marks.TryGetValue(key, out var mark) && ImGui.GetFrameCount() - mark.Frame is >= 0 and <= 1)
        {
            (min, max) = (mark.Min, mark.Max);
            return true;
        }

        min = max = default;
        return false;
    }
}

/// <summary> The guide: four steps to hold hands with a friend, then optional steps on touch, companions and Body.
/// With adult content on, four more steps follow. </summary>
internal sealed class GuideWindow : Window
{
    /// <summary> One thing a step checks: what it says once done, what it says until then. </summary>
    private readonly record struct Check(string Done, string Waiting, bool Ok);

    /// <summary> The parts of the guide: the path everyone takes, the optional rest, and what only shows with adult content on. </summary>
    private enum Chapter
    {
        Core,
        More,
        Adult,
    }

    private sealed record Step(Chapter Part, FontAwesomeIcon Icon, string Title, Func<string> Text, string[] Marks, Action? Go, Func<Check[]>? Checks, string Note = "");

    private const float Width = 410f;

    private readonly Plugin plugin;
    private readonly Step[] steps;

    /// <summary> Over each step's title: which step of which part it is, made once. </summary>
    private readonly string[] labels;

    /// <summary> The last step of the path everyone takes, the first of More, and the first for adults. </summary>
    private readonly int coreEnd, firstMore, firstAdult;

    private int step;
    private long shownAt;
    private bool placeNext;

    /// <summary> Who the user held hands with while the guide was open: the tick stays once it was done. </summary>
    private string heldWith = string.Empty;

    /// <summary> The outlines of one frame, kept so drawing makes no new list. </summary>
    private readonly List<(Vector2 Min, Vector2 Max)> boxes = new();

    /// <summary> The ticks of a step, kept so drawing makes no new arrays. </summary>
    private readonly Check[] oneCheck = new Check[1], twoChecks = new Check[2], threeChecks = new Check[3];

    /// <summary> Words made once and kept, so drawing a frame makes no new text. </summary>
    private readonly Phrases phrases = new();

    private (int Key, int Both) petFor = (-1, -1);
    private string petText = string.Empty;
    private (int Key, int Both, int Stay) thingFor = (-1, -1, -1);
    private string thingText = string.Empty;
    private readonly Check[] thingChecks = new Check[2];

    private static float S => Theme.Scale;

    public GuideWindow(Plugin plugin, Action<MainWindow.Tab> showMain, Action<SettingsWindow.Page> showSettings)
        : base("Entwine guide##EntwineGuide", ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar)
    {
        this.plugin = plugin;

        AllowPinning = false;
        AllowClickthrough = false;
        AllowBackgroundBlur = false;

        void ShowTouch()
        {
            showMain(MainWindow.Tab.Touch);
            GuideMarks.ScrollTo("mine-touch");
        }

        void ShowCompanions()
        {
            showMain(MainWindow.Tab.Companions);
            GuideMarks.ScrollTo("companions-edit");
        }

        void ShowFriend()
        {
            showMain(MainWindow.Tab.Companions);
            GuideMarks.ScrollTo("friend-summon");
        }

        void ShowBody()
        {
            showMain(MainWindow.Tab.Body);
            GuideMarks.ScrollTo("mine-body");
        }

        void ShowHowYouPair()
        {
            showSettings(SettingsWindow.Page.Pairs);
            GuideMarks.ScrollTo("pairs-switch");
        }

        void ShowMenu()
        {
            showMain(MainWindow.Tab.Intimate);
            if (plugin.Intimate is { Status.Running: true } service)
                service.OpenMenu();
        }

        void ShowVoices()
        {
            showMain(MainWindow.Tab.Intimate);
            TopicPages.Point(IntimatePanel.WhoRow, Topic.Sounds, MainItem.Intimate);
        }

        steps =
        [
            new(Chapter.Core, FontAwesomeIcon.Heart, "Welcome to Entwine",
                () => "Characters that really touch: hands that hold, hugs, kisses, and companions of your own. Here is how to hold a friend's hand. About five minutes.",
                [], null, null,
                "It all runs on your computer. Nothing is sent until you turn on pairing."),

            new(Chapter.Core, FontAwesomeIcon.PowerOff, "Switch it on",
                () => "The switch at the top starts Entwine. Off, nothing moves.",
                ["main-switch"], () => showMain(MainWindow.Tab.Overview), () => One(new("Entwine is on", "Entwine is off", Config.Enabled))),

            new(Chapter.Core, FontAwesomeIcon.UserFriends, "Pair with a friend",
                () => "Click your friend in the game. Overview then has a button to ask them to pair. They press Accept.",
                ["overview-pair", "overview-paired"], () => showMain(MainWindow.Tab.Overview), PairedChecks,
                "What you share is locked: only you two can read it."),

            new(Chapter.Core, FontAwesomeIcon.HandHoldingHeart, "Hold hands and hug",
                () => "Once paired, stand close: you both show up on Overview by yourselves. Hands that come close take hold. Face each other for a hug. With Kiss on you kiss when you stand closer still. The switches for all three are here; From behind and Side by side are under Hugs, on the Touch tab.",
                ["overview-hold", "overview-hug"], () => showMain(MainWindow.Tab.Overview), HoldChecks,
                "Their card says what is going on, and why when something does not."),

            new(Chapter.More, FontAwesomeIcon.HandSparkles, "Pet and hold",
                PetText,
                ["touch-keepon"], ShowTouch, PetChecks,
                "Only where the other person allows it. Places nobody may touch are picked here, and how close each person may come on Pairs."),

            new(Chapter.More, FontAwesomeIcon.Thumbtack, "A hold that stays",
                () => "Switch on Holds stay on the Touch tab, then hold someone with the mouse: your hand, or your foot, stays when you let go, until you take it off. Its key, held as you let go, does it for one hold. It works on yourself too.",
                ["touch-place"], ShowTouch, PlacedChecks,
                "Move out of its reach and it lets go."),

            new(Chapter.More, FontAwesomeIcon.ShoePrints, "Hands and feet on things",
                ThingText,
                ["touch-things"], ShowTouch, ThingChecks,
                "Walk away, turn round or leave the zone and it lets go."),

            new(Chapter.More, FontAwesomeIcon.Crosshairs, "Sync and Adjust",
                () => "While one of you plays a looping emote, their card on Overview has Sync and Adjust. Sync starts your emotes together. Adjust moves and turns them, you or both from where you are; its Line up puts one exactly on the other. "
                      + "In an animation from the Animations tab, how you two are to each other is kept for the next time.",
                ["overview-emotes"], () => showMain(MainWindow.Tab.Overview), null,
                "Your pair sees the same, and your other pairs near can see where Adjust has you."),

            new(Chapter.More, FontAwesomeIcon.Globe, "How you pair",
                () => "The cog on Pairs opens How you pair. By asking: you ask them, or they ask you. Synced people too: also people your sync plugin syncs you with, and you both say yes once. "
                      + "Anyone near too: also whoever near you picked it as well, without a question, until you part.",
                ["pairs-switch"], ShowHowYouPair, () => One(new("Pairing is on", "Pairing is off", Config.PairingEnabled)),
                "On Anyone near, see what you show as public. Keep away sends somebody off, and Ask to pair makes them a pair that stays."),

            new(Chapter.More, FontAwesomeIcon.Walking, "Companions",
                () => "On Companions, press New, then Companion, for a character of your own. It follows you, and holds your hand when you stand close. Click it in the list for its page: Does what I do, under Emotes, lets it sit and dance along. "
                      + "The figure with a pen beside it, here and on Overview, sets its body and touch.",
                ["companions-new", "companions-edit"], ShowCompanions, CompanionChecks,
                "Your pairs see your companions. They work in GPose too."),

            new(Chapter.More, FontAwesomeIcon.Film, "Animations",
                () => "The Animations tab has the animations for two from your Penumbra mods, in folders once there are many. Click an animation: it plays on you and a companion, where you stand or sit. "
                      + "Pick a pair instead and it asks them first, then plays on both your screens. The two arrows swap your parts. The heart on an animation keeps it under Loved. Dances and Solo are for you alone; your pairs near you see them. "
                      + "Put a companion in your own place, and two of them play together.",
                ["animations-with"], () => showMain(MainWindow.Tab.Animations), AnimationChecks,
                "Walk away or press Stop and it is over; Play again brings it back. The camera beside Stop shows you both from a good side. The cog has the options."),

            new(Chapter.More, FontAwesomeIcon.Meteor, "A floating friend",
                () => "Summon, under Floating friends on Companions, brings a little heart that floats round you. Click it for its page: Where sends it to a hand that is free. New adds more, three at the most. "
                      + "Under Model, Your own takes an .obj file of yours.",
                ["friend-summon"], ShowFriend, FriendChecks,
                "Only you see it. It needs Penumbra."),

            new(Chapter.More, FontAwesomeIcon.Bars, "Make it yours",
                () => "Body has a tile for each thing about your character: how it jiggles, the face it keeps, how fast its emotes play. Click one for its page. Settings, General, Main window tabs picks the tabs: one you switch off is a page of the settings instead.",
                ["mine-body"], ShowBody, null,
                "Looking for something? The magnifier at the top of the main window finds every setting. Settings, Keys has every key Entwine uses."),

            new(Chapter.Adult, FontAwesomeIcon.PepperHot, "Adult content",
                AdultText,
                ["adult-switch"], () => showSettings(SettingsWindow.Page.General), () => One(new("Adult content is on", "Adult content is off", Config.AdultContent)),
                "Nothing adult is sent to your pairs while it is off, and you see nothing of theirs. People you just met get none of it, unless you both switch that on."),

            new(Chapter.Adult, FontAwesomeIcon.PuzzlePiece, "What do you do?",
                () => "On Body, pick what you are. Giver goes into others, Receiver takes them in, Both does both, Just touch is hands only. One is picked for your body: press Done if it fits. "
                      + "Then stand close, face each other and play a looping emote. Parts find each other by themselves.",
                ["mine-parts"], () => showMain(MainWindow.Tab.Body), PartsChecks,
                "My parts, under it, switches single parts on and off."),

            new(Chapter.Adult, FontAwesomeIcon.Fire, "The intimate menu",
                () => "It opens by itself once something goes in, or on your own with Start. Click its bar to set the pace for you both. Climax brings you there together, "
                      + "and Pull out does too, but comes out just before. The row under it says who is where: click a place to go there, or to send a floating friend. "
                      + "Stay keeps you in place, so a key does not walk you out of it; it is on from the start, and keeping at it sets you free. The cross ends the round; it asks once first.",
                ["intimate-mode", "menu-climax", "menu-into", "menu-stay", "menu-end"], ShowMenu, MenuChecks,
                "Your pair shares the pace and the climax, and your other pairs near see and hear it too, with adult content on. Also when you are on your own. Want to see cum? Switch it on, on the Intimate tab. It needs Penumbra."),

            new(Chapter.Adult, FontAwesomeIcon.MicrophoneAlt, "Voices",
                () => "Everybody can have a voice of their own. On Intimate, Sounds, pick who it is for and a voice, and hear one with the arrow beside it. How much and How intense set how much they say and how wild it gets. "
                      + "On Each thrust a moan comes with every stroke, on Vibe it keeps one mood. New makes one of your own out of it, with its own name and sliders.",
                ["sounds-voice"], ShowVoices, () => One(new("Moans are on", "Moans are off", Config.MoanSounds.Source != SoundSource.Off)),
                "Moans are off from the start: switch them on under Loudness. Pairs who have moans on hear your voice as you set it."),
        ];

        firstMore = Array.FindIndex(steps, s => s.Part == Chapter.More);
        firstAdult = Array.FindIndex(steps, s => s.Part == Chapter.Adult);
        coreEnd = firstMore - 1;

        labels = new string[steps.Length];
        for (var i = 0; i < steps.Length; i++)
        {
            var part = steps[i].Part;
            var first = part switch { Chapter.Core => 0, Chapter.More => firstMore, _ => firstAdult };
            var count = part switch { Chapter.Core => firstMore, Chapter.More => firstAdult - firstMore, _ => steps.Length - firstAdult };
            var name = part switch { Chapter.Core => "STEP", Chapter.More => "MORE", _ => "FOR ADULTS" };
            labels[i] = $"{name} {i - first + 1} OF {count}";
        }
    }

    /// <summary> How many steps the guide has now; the adult steps count only with adult content on.
    /// The step with the adult switch stays while the user is looking at it. </summary>
    private int Count => Config.AdultContent ? steps.Length : step == firstAdult ? firstAdult + 1 : firstAdult;

    private Configuration Config => plugin.Configuration;

    /// <summary> How many steps the guide has right now. </summary>
    public int StepCount => Count;

    /// <summary> For the offline preview's checks: the first step for adults, the last of the path everyone takes, and the first of More. </summary>
    internal int GateStep => firstAdult;

    internal int CoreEnd => coreEnd;

    internal int MoreStep => firstMore;

    /// <summary> For the offline preview's checks: the words, the title and the grey line of a step as it shows them right now. </summary>
    internal string StepText(int index) => steps[Math.Clamp(index, 0, steps.Length - 1)].Text();

    internal string StepTitle(int index) => steps[Math.Clamp(index, 0, steps.Length - 1)].Title;

    internal string StepNote(int index) => steps[Math.Clamp(index, 0, steps.Length - 1)].Note;

    /// <summary> For the offline preview's checks: the names of what a step makes glow. </summary>
    internal IReadOnlyList<string> StepMarks(int index) => steps[Math.Clamp(index, 0, steps.Length - 1)].Marks;

    /// <summary> For the offline preview's checks: how many of the step's outlines were on screen when the guide was drawn last. </summary>
    internal int MarksShown { get; private set; }

    /// <summary> For the offline preview's checks: the buttons of the footer as drawn last. </summary>
    internal string FooterShown { get; private set; } = string.Empty;

    /// <summary> For the offline preview's checks: the step on show. </summary>
    internal int StepShown => step;

    /// <summary> Opens the guide at its first step. </summary>
    public void Start()
    {
        if (!Config.GuideShown)
        {
            Config.GuideShown = true;
            Config.Save();
        }

        IsOpen = true;
        GuideMarks.Active = true;
        placeNext = true;
        heldWith = string.Empty;
        Show(0);
    }

    /// <summary> Goes to a step, and opens the window that step is about. </summary>
    public void Show(int index)
    {
        step = Math.Clamp(index, 0, Count - 1);
        shownAt = Environment.TickCount64;
        GuideMarks.ForgetScroll();
        steps[step].Go?.Invoke();

        BringToFront();
    }

    public override void OnOpen() => GuideMarks.Active = true;

    public override void OnClose()
    {
        GuideMarks.Active = false;
        GuideMarks.ForgetScroll();
    }

    public override void PreDraw()
    {
        IsPinned = false;
        IsClickthrough = false;

        Theme.Push();
        if (!placeNext)
            return;

        placeNext = false;
        var screen = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(screen.X * 0.5f, screen.Y * 0.42f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
    }

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        var width = Width * S;
        if (step >= Count)
        {
            // Adult content went off on a step for adults: back to the step with its switch.
            step = firstAdult;
            Show(firstAdult);
        }

        var current = steps[step];
        var now = Environment.TickCount64;

        DrawProgress(width, now);
        ImGui.Dummy(new Vector2(0f, 2f * S));

        var fresh = Math.Clamp((now - shownAt) / 220f, 0f, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 0.2f + 0.8f * fresh * fresh * (3f - 2f * fresh));

        DrawTitle(current, width);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextUnformatted(current.Text());
        ImGui.PopTextWrapPos();

        if (current.Checks?.Invoke() is { Length: > 0 } checks)
        {
            ImGui.Dummy(new Vector2(0f, 2f * S));
            foreach (var check in checks)
                DrawCheck(check);
        }

        if (current.Note.Length > 0)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            ImGui.TextColored(Theme.Faint, current.Note);
            ImGui.PopTextWrapPos();
        }

        var shown = 0;
        boxes.Clear();
        for (var i = 0; i < current.Marks.Length; i++)
        {
            if (!GuideMarks.TryGet(current.Marks[i], out var min, out var max))
                continue;

            shown++;
            var joined = false;
            for (var b = 0; b < boxes.Count && !joined; b++)
            {
                var (bMin, bMax) = boxes[b];
                var near = 12f * S;
                if (min.X <= bMax.X + near && max.X >= bMin.X - near && min.Y <= bMax.Y + near && max.Y >= bMin.Y - near)
                {
                    boxes[b] = (Vector2.Min(bMin, min), Vector2.Max(bMax, max));
                    joined = true;
                }
            }

            if (!joined)
                boxes.Add((min, max));
        }

        MarksShown = shown;
        foreach (var (min, max) in boxes)
            Highlight(min, max, step + 1, now);

        ImGui.PopStyleVar();
        DrawFooter(width, current, shown);
    }

    /// <summary> The first step of the part the step on show is in, and the step after its last that can be shown now. </summary>
    private (int First, int End) ChapterOf(int index)
    {
        var first = index >= firstAdult ? firstAdult : index >= firstMore ? firstMore : 0;
        var end = index >= firstAdult ? steps.Length : index >= firstMore ? firstAdult : firstMore;
        return (first, Math.Min(end, Count));
    }

    /// <summary> A dot for each step of the part on show only (so "STEP 1 OF 4" has four), from pink to blue, the steps behind filled in and the one on show glowing. </summary>
    private void DrawProgress(float width, long now)
    {
        var (first, end) = ChapterOf(step);
        var count = Math.Max(1, end - first);
        var radius = 6.5f * S;
        var height = 24f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var span = MathF.Max(1f, count - 1);
        var gap = (width - radius * 2f) / span;
        Vector2 At(int i) => new(min.X + radius + gap * (i - first), min.Y + height * 0.5f);

        list.AddLine(At(first), At(first + count - 1), Theme.U32(Theme.Line), 2f * S);
        if (step > first)
        {
            var reached = Theme.U32(Theme.Blend((step - first) / span));
            list.AddRectFilledMultiColor(At(first) - new Vector2(0f, 1f * S), At(step) + new Vector2(0f, 1f * S), Theme.U32(Theme.Pink), reached, reached, Theme.U32(Theme.Pink));
        }

        var pulse = 0.5f + 0.5f * MathF.Sin(now / 1000f * 3.2f);
        var jumpTo = -1;
        for (var i = first; i < first + count; i++)
        {
            var centre = At(i);
            var colour = Theme.Blend((i - first) / span);
            var hit = radius + 4f * S;
            ImGui.SetCursorScreenPos(centre - new Vector2(hit, hit));
            ImGui.PushID(i);
            if (ImGui.InvisibleButton("##step", new Vector2(hit, hit) * 2f))
                jumpTo = i;
            ImGui.PopID();
            if (ImGui.IsItemHovered())
                Ui.Tooltip($"{i - first + 1}. {steps[i].Title}");

            if (i < step)
            {
                list.AddCircleFilled(centre, radius, Theme.U32(colour), 20);
            }
            else if (i == step)
            {
                list.AddCircle(centre, radius + 3f * S + 2.5f * S * pulse, Theme.U32(colour, 0.25f + 0.45f * (1f - pulse)), 28, 2f * S);
                list.AddCircleFilled(centre, radius, Theme.U32(colour), 20);
                list.AddCircleFilled(centre, radius * 0.42f, 0xFFFFFFFF, 12);
            }
            else
            {
                list.AddCircleFilled(centre, radius, Theme.U32(Theme.Card), 20);
                list.AddCircle(centre, radius, Theme.U32(Theme.Faint), 20, 1.5f * S);
            }
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        if (jumpTo >= 0 && jumpTo != step)
            Show(jumpTo);
    }

    /// <summary> The step's sign in a soft circle, which step of which part it is, and its title. </summary>
    private void DrawTitle(Step current, float width)
    {
        var radius = 21f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var centre = min + new Vector2(radius, radius);
        var (first, end) = ChapterOf(step);
        var tone = Theme.Blend((step - first) / MathF.Max(1f, end - first - 1));

        list.AddCircleFilled(centre, radius, Theme.U32(Theme.Pink, 0.13f), 40);
        list.AddCircleFilled(centre + new Vector2(radius * 0.35f, radius * 0.2f), radius * 0.72f, Theme.U32(Theme.Blue, 0.10f), 40);
        list.AddCircle(centre, radius, Theme.U32(tone, 0.6f), 40, 1.5f * S);
        if (step == 0)
            Ui.Rings(list, centre, radius * 0.4f, 2.6f * S);
        else
            Ui.IconAt(list, current.Icon, centre, Theme.U32(Theme.Text));

        var line = ImGui.GetTextLineHeight();
        var textX = min.X + radius * 2f + 13f * S;
        list.AddText(new Vector2(textX, centre.Y - line - 1f * S), Theme.U32(tone), labels[step]);
        list.AddText(new Vector2(textX, centre.Y + 1f * S), Theme.U32(Theme.Text), current.Title);

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, radius * 2f + 4f * S));
    }

    /// <summary> One thing the step checks: a tick once it is done, an empty ring until then. </summary>
    private static void DrawCheck(Check check)
    {
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var radius = 7f * S;
        var centre = new Vector2(min.X + radius + 1f * S, min.Y + line * 0.5f);
        if (check.Ok)
        {
            list.AddCircleFilled(centre, radius, Theme.U32(Theme.Good), 20);
            list.PathLineTo(centre + new Vector2(-3.2f, 0.2f) * S);
            list.PathLineTo(centre + new Vector2(-0.8f, 2.6f) * S);
            list.PathLineTo(centre + new Vector2(3.4f, -2.4f) * S);
            list.PathStroke(Theme.U32(Theme.Window with { W = 1f }), ImDrawFlags.None, 1.8f * S);
        }
        else
        {
            list.AddCircle(centre, radius - 0.5f * S, Theme.U32(Theme.Faint), 20, 1.5f * S);
        }

        ImGui.Dummy(new Vector2(radius * 2f + 2f * S, line));
        ImGui.SameLine(0f, 8f * S);
        ImGui.TextColored(check.Ok ? Theme.Text : Theme.Muted, check.Ok ? check.Done : check.Waiting);
    }

    private const string ShowMeLabel = "Show me", SkipLabel = "Skip the guide", MoreLabel = "More", BackLabel = "Back";

    /// <summary> The buttons under a step: Show me and Skip on the left, Back and Next (or Done) on the right.
    /// At the end of the basic steps: More next to Done, and no Skip. </summary>
    private void DrawFooter(float width, Step current, int shown)
    {
        ImGui.Dummy(new Vector2(0f, 2f * S));
        var start = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(start, start + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.8f));
        ImGui.Dummy(new Vector2(width, 4f * S));

        var left = ImGui.GetCursorPosX();
        var last = step == Count - 1;
        var atCoreEnd = step == coreEnd && !last;
        var showMe = current.Marks.Length > 0 && shown == 0;
        var skip = !last && !atCoreEnd;
        var drewLeft = false;
        if (showMe)
        {
            if (Ui.Button(ShowMeLabel, FontAwesomeIcon.Eye, tooltip: "Opens what this step is about."))
                Show(step);
            drewLeft = true;
        }

        if (skip)
        {
            if (drewLeft)
                ImGui.SameLine(0f, 6f * S);
            if (Ui.Button(SkipLabel, tooltip: "Find it again in Settings, General."))
                IsOpen = false;
            drewLeft = true;
        }

        var done = last || atCoreEnd;
        var next = done ? "Done" : "Next";
        var nextIcon = done ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight;
        var nextWidth = Ui.ButtonWidth(next, nextIcon);
        var moreWidth = atCoreEnd ? Ui.ButtonWidth(MoreLabel, FontAwesomeIcon.ArrowRight) + 6f * S : 0f;
        var backWidth = step > 0 ? Ui.ButtonWidth(BackLabel) + 6f * S : 0f;
        var rightX = left + width - nextWidth - moreWidth - backWidth;
        if (drewLeft)
            ImGui.SameLine(rightX);
        else
            ImGui.SetCursorPosX(rightX);

        if (step > 0)
        {
            if (Ui.Button(BackLabel))
                Show(step - 1);
            ImGui.SameLine(0f, 6f * S);
        }

        if (atCoreEnd)
        {
            if (Ui.Button(MoreLabel, FontAwesomeIcon.ArrowRight, tooltip: "A few more things, for when you want them: petting, placing a hand, emotes, companions and your body."))
                Show(step + 1);
            ImGui.SameLine(0f, 6f * S);
        }

        if (Ui.Button(next, nextIcon, primary: true, tooltip: atCoreEnd ? "That is all you need. The rest is in the guide any time: Settings, General." : null))
        {
            if (done)
                IsOpen = false;
            else
                Show(step + 1);
        }

        FooterShown = (showMe, skip, atCoreEnd, done) switch
        {
            (true, true, _, _) => "Show me, Skip, Next",
            (true, false, true, _) => "Show me, More, Done",
            (true, false, false, _) => "Show me, Done",
            (false, true, _, _) => "Skip, Next",
            (false, false, true, _) => "More, Done",
            _ => "Done",
        };
    }

    /// <summary> The marker's pulsing line around a place, over every window; the settings' search points with it too. Gives back how far out it lies. </summary>
    internal static float Outline(Vector2 min, Vector2 max, long now)
    {
        var list = ImGui.GetForegroundDrawList();
        var pulse = 0.5f + 0.5f * MathF.Sin(now / 1000f * 3.2f);

        var colour = Theme.Full.Blend(0.35f);
        var pad = (4f + 2f * pulse) * S;
        var rounding = 7f * S;

        for (var k = 3; k >= 1; k--)
        {
            var spread = pad + k * 3f * S;
            list.AddRect(min - new Vector2(spread, spread), max + new Vector2(spread, spread), Theme.U32(colour, (0.07f + 0.05f * pulse) * (4 - k)), rounding + k * 3f * S, ImDrawFlags.None, 2f * S);
        }

        list.AddRect(min - new Vector2(pad, pad), max + new Vector2(pad, pad), Theme.U32(colour, 0.95f), rounding, ImDrawFlags.None, 2.2f * S);
        return pad;
    }

    /// <summary> A glowing outline around what a step is about, with the step's number at its corner. </summary>
    private static void Highlight(Vector2 min, Vector2 max, int number, long now)
    {
        var list = ImGui.GetForegroundDrawList();
        var pad = Outline(min, max, now);

        var badge = min - new Vector2(pad, pad);
        var radius = 9.5f * S;
        list.AddCircleFilled(badge, radius + 1.5f * S, Theme.U32(Theme.Window with { W = 1f }), 20);
        list.AddCircleFilled(badge, radius, Theme.U32(Theme.Full.Pink), 20);
        var text = Numbers[Math.Clamp(number, 0, Numbers.Length - 1)];
        var size = ImGui.CalcTextSize(text);
        list.AddText(new Vector2(MathF.Round(badge.X - size.X * 0.5f), MathF.Round(badge.Y - size.Y * 0.5f)), Theme.U32(Theme.Full.OnAccent), text);
    }

    /// <summary> Numbers as text, made once. </summary>
    private static readonly string[] Numbers = BuildNumbers();

    private static string[] BuildNumbers()
    {
        var words = new string[33];
        for (var i = 0; i < words.Length; i++)
            words[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return words;
    }

    private static string Number(int n) => Numbers[Math.Clamp(n, 0, Numbers.Length - 1)];

    private Check[] One(Check check)
    {
        oneCheck[0] = check;
        return oneCheck;
    }

    private Check[] PartsChecks()
    {
        var name = plugin.Deformer.LocalName;
        if (name.Length == 0)
            return One(new(string.Empty, "Log in with a character", false));

        var role = Config.SavedSetup(name)?.Role ?? PlayRole.Unset;
        return One(new(phrases.Get(1, PlayRoles.Name(role), string.Empty, static (a, _) => $"You picked {a}"), "Not picked yet", role != PlayRole.Unset));
    }

    /// <summary> The user's own setup, or the one their character gets the first time when there is none yet: every place on. </summary>
    private CharacterSetup? Mine()
    {
        var name = plugin.Deformer.LocalName;
        return name.Length == 0 ? null : Config.SavedSetup(name) ?? CharacterSetup.CreateOpen(name);
    }

    /// <summary> Holding hands and hugs switched on, and a hand held with someone, once, while the guide is open. </summary>
    private Check[] HoldChecks()
    {
        var setup = Mine();
        var holding = setup != null && setup.Holding && (setup.Hands ?? []).Exists(hand => hand.Enabled);
        if (heldWith.Length == 0)
            heldWith = HeldWith();

        threeChecks[0] = new("Holding hands is on", "Holding hands is off", holding);
        threeChecks[1] = new("Hugs are on", "Hugs are off", setup?.Hugs == true);
        threeChecks[2] = new(phrases.Get(2, heldWith, string.Empty, static (a, _) => $"Held hands with {a}"), "No hand held yet", heldWith.Length > 0);
        return threeChecks;
    }

    /// <summary> Who the user's character holds hands with right now; empty while nobody. </summary>
    private string HeldWith()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (deformer.LocalName.Length == 0 || deformer.Find(deformer.LocalName) is not { Present: true } own)
                return string.Empty;

            foreach (var other in deformer.Scene)
            {
                if (!ReferenceEquals(other, own) && (Together.Holding(own.Runtime, other.Runtime) || Together.Holding(other.Runtime, own.Runtime)))
                    return other.Name;
            }
        }

        return string.Empty;
    }

    /// <summary> How to pet and hold, with the keys as they are set. </summary>
    private string PetText()
    {
        var now = (Config.ActKey, Config.ActBothKey);
        if (now == petFor)
            return petText;

        var names = ActInput.KeyNames;
        string Name(int key) => names[Math.Clamp(key, 0, names.Length - 1)];
        var key = Config.ActKey > 0 ? Config.ActKey : Config.ActBothKey;
        var both = Config.ActKey > 0 && Config.ActBothKey > 0 && Config.ActBothKey != Config.ActKey ? $" {Name(Config.ActBothKey)} uses both hands." : string.Empty;
        const string rest = " Keep the button down to hold, drag to move your hand.";
        petText = key > 0
            ? $"Hold {Name(key)} and click someone to pet them.{rest}{both} Keep mouse on, on the Touch tab, does it without a key."
            : $"Press Keep mouse on, on the Touch tab, and click someone to pet them.{rest}";
        petFor = now;
        return petText;
    }

    /// <summary> How to put a hand or foot on the ground, a wall or furniture, with the keys as they are set. </summary>
    private string ThingText()
    {
        if (!Config.TouchThings)
            return "Switch on Touch things on the Touch tab. Then your hands and feet go on the ground, walls and furniture too.";

        var now = (Config.ActKey, Config.ActBothKey, Config.StayKey);
        if (now == thingFor)
            return thingText;

        var names = ActInput.KeyNames;
        string Name(int key) => names[Math.Clamp(key, 0, names.Length - 1)];
        var back = ActInput.StayKeyName(Config) is { } stay ? $" {stay} as you let go takes it back." : string.Empty;
        var key = Config.ActKey > 0 ? Config.ActKey : Config.ActBothKey;
        thingText = key > 0
            ? $"Hold {Name(key)} and press the ground, a wall or furniture: keep the button down, and your hand or foot goes there and stays.{back} "
              + "Press your own hand or foot to pick it up again. A foot out to the side takes your hips with it."
            : "Pick a key for touching first, in Settings, Keys: the ground and things work only with it held, so the mouse still turns the camera.";
        thingFor = now;
        return thingText;
    }

    /// <summary> A key set for touching, and a hand or foot kept on a thing, once. </summary>
    private Check[] ThingChecks()
    {
        var key = Config.ActKey > 0 ? Config.ActKey : Config.ActBothKey;
        thingChecks[0] = new(phrases.Get(10, ActInput.KeyNames[Math.Clamp(key, 0, ActInput.KeyNames.Length - 1)], string.Empty, static (a, _) => $"Touching with {a} held"),
            "No key set for touching", key > 0);
        if (!Config.TouchThings)
            thingChecks[0] = new(string.Empty, "Touch things is off", false);
        thingChecks[1] = new(string.Empty, "Nothing on a thing yet", false);
        foreach (var hold in plugin.Acts.Kept)
        {
            if (hold.World != null)
            {
                thingChecks[1] = new(ActInput.KeptWords(hold), string.Empty, true);
                break;
            }
        }

        return thingChecks;
    }

    private const string AdultOn = "It is on, in Settings, General. Off hides all of it again.";
    private const string AdultOff = "It is off now. Switch it on to go on, or press Done.";

    /// <summary> Where the adult switch is, and what the guide does with it off and on. </summary>
    private string AdultText() => Config.AdultContent ? AdultOn : AdultOff;

    private Check[] PetChecks()
    {
        var setup = Mine();
        var places = 0;
        foreach (var template in PartTemplates.Spots)
        {
            if (setup != null && (!template.Adult || Config.AdultContent) && PartTemplates.IsOffered(setup, template.Id))
                places++;
        }

        var done = phrases.Get(3, Number(places), string.Empty, static (a, _) => a == "1" ? "Others may touch you: 1 place" : $"Others may touch you: {a} places");
        return One(new(done, "Nobody may touch you yet", places > 0));
    }

    private Check[] PlacedChecks()
    {
        var setup = Mine();
        var placed = new Check(string.Empty, "No hand stays yet", false);
        if (plugin.Acts.Kept.Count > 0)
            return One(new(ActInput.KeptWords(plugin.Acts.Kept[0]), string.Empty, true));

        foreach (var hand in setup?.Hands ?? [])
        {
            if (hand.PinTo.Length > 0 && (!hand.PinAdult || Config.AdultContent))
            {
                var where = phrases.Get(4, hand.PinTo, hand.PinSpot, static (a, b) => $"{a}'s {b.ToLowerInvariant()}");
                placed = new(phrases.Get(5, hand.Name, where, static (a, b) => $"{a} on {b}"), string.Empty, true);
                break;
            }
        }

        return One(placed);
    }

    private Check[] CompanionChecks()
    {
        var count = Config.Companions?.Count ?? 0;
        var done = phrases.Get(6, Number(count), string.Empty, static (a, _) => a == "1" ? "1 companion made" : $"{a} companions made");
        return One(new(done, "No companion yet", count > 0));
    }

    private Check[] AnimationChecks() => One(new("You played one", "None played yet", Config.AnimLately is { Count: > 0 }));

    private Check[] FriendChecks() => One(new("It is out", "Not out yet", plugin.Orbiters is { AnyOut: true }));

    /// <summary> Intimate mode's switch, and whether a round goes on right now. </summary>
    private Check[] MenuChecks()
    {
        var (running, with, _) = plugin.Intimate?.Status ?? (false, string.Empty, false);
        twoChecks[0] = new("Intimate mode is on", "Intimate mode is off", Config.IntimateMode);
        twoChecks[1] = new(with.Length > 0 ? phrases.Get(7, with, string.Empty, static (a, _) => $"Going on with {a}") : "Going on alone", "Not going on yet", Config.IntimateMode && running);
        return twoChecks;
    }

    private Check[] PairedChecks()
    {
        var pairing = plugin.Pairing;
        string? first = null;
        var count = 0;
        foreach (var link in Config.Links ?? [])
        {
            if (pairing.Identity.Length == 0 || !link.IsFor(pairing.Identity) || Config.Rests(link))
                continue;

            first ??= link.Name;
            count++;
        }

        var who = count == 0 ? string.Empty
            : count == 1 ? phrases.Get(8, first!, string.Empty, static (a, _) => $"Paired with {a}")
            : phrases.Get(9, first!, Number(count - 1), static (a, b) => b == "1" ? $"Paired with {a} and 1 other" : $"Paired with {a} and {b} others");
        threeChecks[0] = new("Pairing is on", "Pairing is off", Config.PairingEnabled);
        threeChecks[1] = new("Connected", "Not connected yet", Config.PairingEnabled && pairing.State == MailboxState.Reachable);
        threeChecks[2] = new(who, "No pair yet", count > 0);
        return threeChecks;
    }
}
