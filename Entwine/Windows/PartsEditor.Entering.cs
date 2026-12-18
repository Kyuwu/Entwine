using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

internal sealed partial class PartsEditor
{
    private static readonly string[] FaceChoices = BuildFaceChoices();

    private static string[] BuildFaceChoices() => BuildFaceChoices(Expressions.All);

    private static string[] BuildFaceChoices(Expression[] faces)
    {
        var choices = new string[faces.Length + 1];
        choices[0] = "None";
        for (var i = 0; i < faces.Length; i++)
            choices[i + 1] = faces[i].Label;
        return choices;
    }

    /// <summary> The faces that are not for adults only, and their names. </summary>
    private static readonly Expression[] PlainFaces = Array.FindAll(Expressions.All, e => !e.Adult);
    private static readonly string[] PlainFaceChoices = BuildFaceChoices(PlainFaces);

    private static readonly string[] FeelChoices = ["Firm", "Soft", "Heavy"];

    /// <summary> The Jiggle card: soft parts that move with the body, the jiggle on deep thrusts (adult content on), and how soft the body is under a hand. </summary>
    private void DrawJiggleCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine, string name, string? mark = null)
    {
        var noAdult = member?.Runtime.NoAdult ?? lookedSmall;
        var sockets = setup.Sockets ?? [];
        var thrusts = IntimateShown(member, lookedSmall) && sockets.Exists(s => s != null);
        if (!Ui.BeginCard("jiggle", setup is { Jiggles: true, Sway: true } && !noAdult ? Theme.Blend(0.5f) : null, mark))
        {
            Ui.EndCard();
            return;
        }

        var help = mine
            ? "How your body moves and gives. Your pairs see it too."
            : Config.IsCompanion(name) ? touchWords.Get(102, name, string.Empty, static (a, _) => $"How {a}'s body moves and gives. Your pairs see it too.")
            : touchWords.Get(103, name, string.Empty, static (a, _) => $"How {a}'s body moves and gives, on your screen only.");
        if (noAdult && !thrusts)
        {
            Ui.CardTitle(FontAwesomeIcon.WaveSquare, "Jiggle", help);
        }
        else
        {
            var jiggles = setup.Jiggles;
            if (Ui.CardTitle(FontAwesomeIcon.WaveSquare, "Jiggle", help, ref jiggles))
            {
                setup.Jiggles = jiggles;
                Config.Save();
            }
        }

        Ui.RowLine();
        ImGui.BeginDisabled(!setup.Jiggles);

        if (!noAdult)
        {
            var on = setup.Sway;
            if (Ui.SwitchRow("When moving", "Butt, thighs and belly lag a little behind a walk, a jump or a dance, and swing back.", ref on, Theme.Blend(0.5f)))
            {
                setup.Sway = on;
                Config.Save();
            }

            if (setup.Sway)
            {
                ImGui.Indent(Under);
                var without = SwayMissing(has);
                if (without.Length > 0)
                    Ui.Wrapped(without, Theme.Muted);
                JiggleRow(SwayParts.Butt, "Butt", has, setup.SwayButt, v => setup.SwayButt = v);
                JiggleRow(SwayParts.Thigh, "Thighs", has, setup.SwayThighs, v => setup.SwayThighs = v);
                JiggleRow(SwayParts.Belly, "Belly", has, setup.SwayBelly, v => setup.SwayBelly = v);
                JiggleRow(SwayParts.Chest, "Chest", has, setup.SwayChest, v => setup.SwayChest = v, "The game moves the chest already: more here comes on top of that. 0 is off.");
                if (Ui.More("jiggle-more", ref jiggleMore))
                {
                    var feel = (int)setup.SwayFeel;
                    if (Ui.ChoiceRow("How it moves", "Firm: quick and small. Soft: in between. Heavy: slow and big.", ref feel, FeelChoices))
                    {
                        setup.SwayFeel = (SwayFeel)Math.Clamp(feel, 0, FeelChoices.Length - 1);
                        Config.Save();
                    }
                }

                ImGui.Unindent(Under);
            }
        }

        if (thrusts)
        {
            var jiggle = sockets.TrueForAll(s => s == null || s.Impacts);
            if (Ui.SwitchRow("On deep thrusts", "A jiggle when something goes in deep and hits home.", ref jiggle))
            {
                sockets.ForEach(s =>
                {
                    if (s != null)
                        s.Impacts = jiggle;
                });
                Config.Save();
            }
        }

        // How soft the body is under a hand has nothing to do with the switch.
        ImGui.EndDisabled();
        var soft = setup.Give * 100f;
        if (Ui.SliderRow("Softness", mine
                ? "How much your body gives under a hand or a bump. 0 %: firm. 100 %: normal. 150 %: extra soft."
                : $"How much {name}'s body gives under a hand or a bump. 0 %: firm. 100 %: normal. 150 %: extra soft.",
                ref soft, 0f, 150f, "%.0f %%", 100f, out var softDone))
            setup.Give = Math.Clamp(soft / 100f, 0f, 1.5f);
        if (softDone)
            Config.Save();

        Ui.EndCard();
    }

    private (int Mask, string Words) swayMissing = (0, string.Empty);

    /// <summary> The line for the soft parts the body that is here can't move: "Your body mod doesn't move the butt or belly."; empty when it moves all three or is not here. </summary>
    private string SwayMissing(HashSet<string>? has)
    {
        if (has == null)
            return string.Empty;

        var mask = (SwayParts.Has(SwayParts.Butt, has) ? 0 : 1) | (SwayParts.Has(SwayParts.Thigh, has) ? 0 : 2) | (SwayParts.Has(SwayParts.Belly, has) ? 0 : 4);
        if (mask == swayMissing.Mask)
            return swayMissing.Words;

        var names = new List<string>(3);
        if ((mask & 1) != 0)
            names.Add("butt");
        if ((mask & 2) != 0)
            names.Add("thighs");
        if ((mask & 4) != 0)
            names.Add("belly");
        var words = names.Count switch
        {
            0 => string.Empty,
            1 => $"Your body mod doesn't move the {names[0]}.",
            2 => $"Your body mod doesn't move the {names[0]} or {names[1]}.",
            _ => "Your body mod doesn't move the butt, thighs or belly.",
        };
        swayMissing = (mask, words);
        return words;
    }

    /// <summary> One part's amount; a line instead where the body that is here has no bone for it. </summary>
    private void JiggleRow(SwayPart part, string label, HashSet<string>? has, float amount, Action<float> set, string help = "How much it moves. 0 is off.")
    {
        if (has != null && !SwayParts.Has(part, has))
            return;

        if (LevelRow(part.Label, label, help, amount > 0f, amount, CharacterSetup.MaxSway) is { } level)
            set(level);
    }

    /// <summary> The Face card: the resting face, and with adult content on the faces during play and at the climax.
    /// Those replace the resting face during intimate mode. </summary>
    private void DrawFaceCard(CharacterSetup setup, SceneMember? member, bool mine, string name)
    {
        var adult = IntimateShown(member, lookedSmall);
        var (faces, choices) = adult ? (Expressions.All, FaceChoices) : (PlainFaces, PlainFaceChoices);
        var held = Expressions.Find(setup.HeldFace);
        var during = adult ? Expressions.Find(setup.Expression) : null;
        if (!Ui.BeginCard("face", setup.Faces && (held != null || during != null) ? Theme.Blend(0.5f) : null))
        {
            Ui.EndCard();
            return;
        }

        var makes = setup.Faces;
        if (Ui.CardTitle(FontAwesomeIcon.Smile, "Face", mine
                ? "The faces you make. Your pairs see them too."
                : Config.IsCompanion(name) ? touchWords.Get(104, name, string.Empty, static (a, _) => $"The faces {a} makes. Your pairs see them too.")
                : touchWords.Get(105, name, string.Empty, static (a, _) => $"The faces {a} makes, on your screen only."), ref makes))
        {
            setup.Faces = makes;
            Config.Save();
        }

        Ui.RowLine();
        ImGui.BeginDisabled(!setup.Faces);

        var at = Array.FindIndex(faces, e => e.Id == setup.HeldFace) + 1;
        if (Ui.ChoiceRow("Resting face", held?.Description ?? "None: the face stays the game's own.", ref at, choices))
        {
            setup.HeldFace = at <= 0 ? Expressions.None : faces[at - 1].Id;
            Config.Save();
        }

        if (held != null)
        {
            ImGui.PushID("held");
            var strength = setup.HeldFaceStrength * 100f;
            if (Ui.SliderRow("How strong", "100 %: the face as made. Less for a hint of it, more to overdo it.", ref strength, 10f, CharacterSetup.MaxFaceStrength * 100f, "%.0f %%", 100f, out var done))
                setup.HeldFaceStrength = Math.Clamp(strength / 100f, 0.1f, CharacterSetup.MaxFaceStrength);
            if (done)
                Config.Save();
            ImGui.PopID();
        }

        if (!adult)
        {
            ImGui.EndDisabled();
            Ui.EndCard();
            return;
        }

        var face = Array.FindIndex(Expressions.All, e => e.Id == setup.Expression) + 1;
        if (Ui.ChoiceRow("While it goes on", during?.Description ?? "A face while something is in, more the deeper.", ref face, FaceChoices))
        {
            setup.Expression = face <= 0 ? Expressions.None : Expressions.All[face - 1].Id;
            Config.Save();
        }

        if (during != null)
        {
            ImGui.PushID("during");
            var strength = setup.ExpressionStrength * 100f;
            if (Ui.SliderRow("How strong", "100 %: the face as made. Less for a hint of it, more to overdo it.", ref strength, 10f, CharacterSetup.MaxFaceStrength * 100f, "%.0f %%", 100f, out var done))
                setup.ExpressionStrength = Math.Clamp(strength / 100f, 0.1f, CharacterSetup.MaxFaceStrength);
            if (done)
                Config.Save();
            ImGui.PopID();
        }

        if (mine && setup.Climax)
        {
            var climax = setup.ClimaxFace;
            if (Ui.SwitchRow("At the climax", "Your face shows the climax.", ref climax))
            {
                setup.ClimaxFace = climax;
                Config.Save();
            }
        }

        var mouths = (setup.Sockets ?? []).FindAll(s => s != null && s.Template == PartTemplates.Mouth);
        if (Config.IntimateMode && mouths.Exists(s => s.Enabled))
            DrawMouthRows(setup, mouths);

        Ui.Wrapped("During intimate mode these take over from the resting face.", Theme.Faint);
        ImGui.EndDisabled();
        Ui.EndCard();
    }

    /// <summary> True when the Intimate card is shown for this character: adult content on, and a body that takes part in it (or one not here to tell). <paramref name="smallOutOfScene"/>: the user's own body, read out of the scene, is drawn as a Lalafell. </summary>
    private bool IntimateShown(SceneMember? member, bool smallOutOfScene = false) => Config.AdultContent && !(member?.Runtime.NoAdult ?? smallOutOfScene);

    /// <summary> How far a row that hangs on the row above it stands in. </summary>
    private static float Under => 14f * S;

    /// <summary> The card: what the body does by itself, part by part. </summary>
    private void DrawIntimateCard(CharacterSetup setup, bool mine)
    {
        var sockets = (setup.Sockets ?? []).FindAll(s => s != null);
        var lively = setup.Reacts || setup.Excited || setup.Expression.Length > 0;
        if (!Ui.BeginCard("intimate", lively ? Theme.Pink : null, mine ? "mine-intimate" : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.CardTitle(FontAwesomeIcon.Fire, mine ? "My body" : "Intimate", mine
            ? "What your body does by itself while something is in it. Seen the same by pairs who have adult content on."
            : "What this body does by itself while something is in it. Seen the same by pairs who have adult content on.");
        Ui.RowLine();

        Ui.Section("Reactions");
        var reacts = LevelRow("react", "Body reacts", "Back arches, head tilts, toes curl. 0 is off.",
            setup.Reacts, setup.ReactStrength, CharacterSetup.MaxReactStrength);
        if (reacts is { } r)
            (setup.Reacts, setup.ReactStrength) = (r > 0f, r > 0f ? r : setup.ReactStrength);

        var trembles = LevelRow("excited", "Trembles", "Shakes a little, more when deep or touched. 0 is off.",
            setup.Excited, setup.ExcitedStrength, CharacterSetup.MaxExcitedStrength);
        if (trembles is { } t)
            (setup.Excited, setup.ExcitedStrength) = (t > 0f, t > 0f ? t : setup.ExcitedStrength);

        Ui.RowLine();
        Ui.Section("Openings");
        if (sockets.Count == 0)
            Ui.Wrapped("Switch on a vagina, anus or mouth under Body first.", Theme.Muted);
        else
            DrawOpeningRows(sockets);

        var mouths = sockets.FindAll(s => s.Template == PartTemplates.Mouth);

        var bending = (setup.Plugs ?? []).FindAll(p => p != null && PartTemplates.BendsFree(p));
        if (bending.Count > 0)
        {
            Ui.RowLine();
            Ui.Section("Plug");
            var bends = bending.TrueForAll(p => p.FreeBend);
            if (Ui.SwitchRow("Bends against bodies", "Bends out of the way when it bumps into a body. Off, it follows its animation.", ref bends))
            {
                bending.ForEach(p => p.FreeBend = bends);
                Config.Save();
            }
        }

        DrawBodyMore(setup, sockets, mouths);
        Ui.EndCard();
    }

    /// <summary> Under More at the end of the body card, each only where it does something: how wide an opening and the mouth open, and whether the head leans in. </summary>
    private void DrawBodyMore(CharacterSetup setup, List<SocketSetup> sockets, List<SocketSetup> mouths)
    {
        var fitting = sockets.FindAll(s => PartTemplates.Find(s.Template) is { Kind: PartKind.Socket } && SurfaceRules.HasEdge(s.Template) && s.AutoOpen);
        var fits = fitting.Count > 0 && fitting.TrueForAll(s => s.OpenToFit);
        var mouthOpen = Config.IntimateMode && setup.MouthFace && mouths.Exists(s => s.Enabled && s.AutoOpen);
        if (!fits && !mouthOpen)
            return;

        Ui.RowLine();
        if (!Ui.More("body-more", ref bodyMore))
            return;

        if (fits)
        {
            ImGui.PushID("opening");
            var wide = fitting[0].FitWidth * 100f;
            if (Ui.SliderRow("How wide", "How wide a vagina or anus opens. 100 % is just as wide as what is in. Less is tighter, more is looser.", ref wide,
                    CharacterSetup.MinFitWidth * 100f, CharacterSetup.MaxFitWidth * 100f, "%.0f %%", 100f, out var settled))
                fitting.ForEach(s => s.FitWidth = Math.Clamp(wide / 100f, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth));
            if (settled)
                Config.Save();
            ImGui.PopID();
        }

        if (mouthOpen)
        {
            ImGui.PushID("mouth");
            var wide = mouths[0].FitWidth * 100f;
            if (Ui.SliderRow("Mouth: how wide", "100 % is just as wide as what is in the mouth. More opens lips and jaw wider.", ref wide,
                    CharacterSetup.MinFitWidth * 100f, CharacterSetup.MaxFitWidth * 100f, "%.0f %%", 100f, out var settled))
                mouths.ForEach(s => s.FitWidth = Math.Clamp(wide / 100f, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth));
            if (settled)
                Config.Save();

            var lean = setup.MouthLean;
            if (Ui.SwitchRow("Head leans in", "The head turns to meet what comes into the mouth at a slant.", ref lean))
            {
                setup.MouthLean = lean;
                Config.Save();
            }

            ImGui.PopID();
        }
    }

    /// <summary> The rows of every opening: whether it opens by itself and as wide as what is in, the bulge and the jiggle. </summary>
    private void DrawOpeningRows(List<SocketSetup> sockets)
    {
        var opening = sockets.FindAll(s => PartTemplates.Find(s.Template) is { Kind: PartKind.Socket });
        if (opening.Count > 0)
        {
            var spread = opening.TrueForAll(s => s.AutoOpen);
            if (Ui.SwitchRow("Opens up", "Widens as something goes in. A mouth opens. Off, it stays shut.", ref spread))
            {
                opening.ForEach(s => s.AutoOpen = spread);
                Config.Save();
            }

            var fitting = opening.FindAll(s => SurfaceRules.HasEdge(s.Template));
            if (fitting.Count > 0)
            {
                ImGui.Indent(Under);
                ImGui.BeginDisabled(!spread);
                var fits = fitting.TrueForAll(s => s.OpenToFit);
                if (Ui.SwitchRow("As wide as what is in", "A vagina or anus spreads as wide as the penis or toy in it is thick. Off, it opens a set amount.", ref fits))
                {
                    fitting.ForEach(s => s.OpenToFit = fits);
                    Config.Save();
                }

                ImGui.EndDisabled();
                ImGui.Unindent(Under);
            }
        }

        var bulge = LevelRow("bulge", "Bulge", "Belly, or throat, bulges where the tip is. 0 is off.",
            sockets.TrueForAll(s => s.Bulge), sockets[0].BulgeSize, CharacterSetup.MaxBulgeSize);
        if (bulge is { } g)
            sockets.ForEach(s => (s.Bulge, s.BulgeSize) = (g > 0f, g > 0f ? g : s.BulgeSize));
    }

    /// <summary> The Face card's row for the mouth: lips and jaw round what is in it (how wide, and the head leaning in, are under More on the Intimate tab). Greyed while the mouth does not open by itself. </summary>
    private void DrawMouthRows(CharacterSetup setup, List<SocketSetup> mouths)
    {
        ImGui.PushID("mouth");
        ImGui.BeginDisabled(!mouths.Exists(s => s.Enabled && s.AutoOpen));
        var mouthFace = setup.MouthFace;
        if (Ui.SwitchRow("Mouth opens round it", "Lips and jaw open wide around what is in the mouth. Needs Opens up on the Intimate tab.", ref mouthFace))
        {
            setup.MouthFace = mouthFace;
            Config.Save();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary> How much the user's own body shows of the climax of intimate mode; its face at the climax is on the Face card. </summary>
    private void DrawClimaxRows(CharacterSetup setup)
    {
        var climax = LevelRow("climax", "My climax", "How much your body shows of the climax: a plug pumps, an entered body trembles and opens. 0 is off: it only keeps the pace.",
            setup.Climax, setup.ClimaxStrength, CharacterSetup.MaxClimaxStrength);
        if (climax is { } c)
            (setup.Climax, setup.ClimaxStrength) = (c > 0f, c > 0f ? c : setup.ClimaxStrength);
    }

    /// <summary> One slider for something that can be off or more or less: 0 is off, 100 % usual. </summary>
    private float? LevelRow(string id, string label, string help, bool on, float level, float most)
    {
        ImGui.PushID(id);
        var percent = on ? level * 100f : 0f;
        float? changed = null;
        if (Ui.SliderRow(label, help, ref percent, 0f, most * 100f, percent < 0.5f ? "Off" : "%.0f %%", 100f, out var done, "100 %"))
            changed = percent < 0.5f ? 0f : Math.Clamp(percent / 100f, 0f, most);
        if (done)
            Config.Save();
        ImGui.PopID();
        return changed;
    }
}
