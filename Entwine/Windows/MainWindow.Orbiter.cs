using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary> The card of the little thing that circles the user, on the Companions tab. </summary>
internal sealed partial class MainWindow
{
    internal const string OrbiterTitle = "Floating friend";

    private const string OrbiterHelp = "A little thing that floats round you. Only you see it: your pairs don't. Needs Penumbra.";


    /// <summary> What the Model list shows for a model of the user's own before a file is picked. </summary>
    internal const string OrbiterOwn = "Your own...";

    private static readonly string[] OrbiterPlaces = ["Round you", "In your hand", "In your vagina", "In your anus", "In your mouth"];

    private bool orbiterMore;
    private FileDialogManager? orbiterFiles;

    /// <summary> The name the Model list gives the user's own model, whether it is one for adults, the file both were read for and when: read again once another is picked, and
    /// every other second, as its .json may say something else by then. </summary>
    private string orbiterOwnFor = string.Empty, orbiterOwnName = string.Empty;
    private bool orbiterOwnAdult;
    private long orbiterOwnReadAt;
    private const long OrbiterOwnReadMs = 2000;

    /// <summary> One line with its button, which model it is, and the rest folded away. </summary>
    private void DrawOrbiter()
    {
        if (plugin.Orbiter is not { } service)
            return;

        var (view, config, scale) = (service.View(), Config.Orbiter ??= new OrbiterConfig(), Theme.Scale);
        if (!Ui.BeginCard("orbiter", view.Out ? Theme.Lilac : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.Icon(FontAwesomeIcon.Meteor, Theme.Lilac);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(OrbiterTitle);
        Search.Named(OrbiterTitle, "A little thing that floats round you, only on your screen.", title: true);
        Ui.Help(OrbiterHelp);

        var width = MathF.Max(Ui.ButtonWidth("Dismiss"), Ui.ButtonWidth("Summon"));
        ImGui.SameLine(ImGui.GetContentRegionMax().X - width);
        if (Ui.Button(view.Out ? "Dismiss" : "Summon", width: width))
        {
            if (view.Out)
                service.Dismiss();
            else
                service.Summon();
        }

        GuideMarks.Item("friend-summon");

        var (models, names, picked, own) = OrbiterChoices(config, service.OffersAdult);
        if (Ui.ChoiceRow("Model", OrbiterModelHelp, ref picked, names))
        {
            if (picked < models.Length)
                config.Model = models[picked].Id;
            else if (own)
                config.Model = OwnModels.Id;
            else
                OpenOrbiterFile(config);
            Config.Save();
        }

        if (config.Model == OwnModels.Id && picked == models.Length)
            DrawOrbiterFileRow(config);

        // Into an opening only with adult content and intimate mode on, and only a model that says how it goes in.
        var adult = Config.AdultContent && Config.IntimateMode && service.GoesIn;
        var places = adult ? OrbiterPlaces : OrbiterPlaces[..2];
        var place = (int)config.Goes < places.Length ? (int)config.Goes : 0;
        var where = OrbiterWhereHelp
                    + (adult ? " In a round alone of intimate mode it goes into your vagina, anus or mouth, and in and out with the pace; the menu switches it there." : string.Empty);
        if (Ui.ChoiceRow("Where", where, ref place, places))
        {
            config.Goes = (OrbiterPlace)place;
            Config.Save();
        }

        if (view.Out && config.Goes == OrbiterPlace.Hand && !Config.Enabled)
            Ui.Wrapped("Switch Entwine on, and it comes to your hand.", Theme.Muted);
        else if (view.Out && adult && config.Goes is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth && !service.InRoundAlone)
            Ui.Wrapped("It goes in once you start a round alone in intimate mode, and comes out when it ends.", Theme.Muted);

        if (view.Note.Length > 0)
            Ui.Wrapped(view.Note, Theme.Warn);

        if (Ui.More("orbiter-more", ref orbiterMore))
        {
            var (size, distance, height, speed) = (config.Size, config.Distance, config.Height, config.Speed);
            if (Ui.SliderRow("Its size", "Times its usual size.", ref size, OrbiterConfig.SizeLeast, OrbiterConfig.SizeMost, "%.1f x", OrbiterConfig.SizeUsual, out var done))
                config.Size = size;
            Saved(done);
            if (Ui.SliderRow("How far out", "How far from you it goes round.", ref distance, OrbiterConfig.DistanceLeast, OrbiterConfig.DistanceMost, "%.2f m", OrbiterConfig.DistanceUsual, out done))
                config.Distance = distance;
            Saved(done);
            if (Ui.SliderRow("How high", "How far above your chest.", ref height, OrbiterConfig.HeightLeast, OrbiterConfig.HeightMost, "%.2f m", OrbiterConfig.HeightUsual, out done))
                config.Height = height;
            Saved(done);
            if (Ui.SliderRow("How fast", "Times its usual pace: once round you in seven seconds.", ref speed, OrbiterConfig.SpeedLeast, OrbiterConfig.SpeedMost, "%.1f x", OrbiterConfig.SpeedUsual, out done))
                config.Speed = speed;
            Saved(done);
        }

        Ui.EndCard();
        orbiterFiles?.Draw();

        void Saved(bool finished)
        {
            if (!finished)
                return;

            config.Sanitize();
            Config.Save();
        }
    }

    /// <summary> Under Model, for one of the user's own: its file, and a button to pick another. </summary>
    internal const string OrbiterModelHelp = "What floats round you. Your own is an .obj file on this computer, read from where it lies; it goes nowhere else, and stays in this list by its name.";
    internal const string OrbiterWhereHelp = "Round you, or in a hand of yours that is free. The heart floats just over it, the others lie in it.";

    /// <summary> What the Model list offers and what is picked in it: Entwine's own models, and one of the user's own from an .obj file on this computer, by its name once it is
    /// picked ("Own"), so it stays in the list as theirs. Those for adults only with "adult"; one picked that is not listed now shows as the first. </summary>
    internal (OrbiterModel[] Models, string[] Names, int Picked, bool Own) OrbiterChoices(OrbiterConfig config, bool adult)
    {
        OrbiterModel[] models = [.. OrbiterModels.Allowed(adult)];
        var name = config.OwnModel.Length > 0 ? OrbiterOwnName(config.OwnModel, models) : OrbiterOwn;
        var hidden = config.OwnModel.Length > 0 && orbiterOwnAdult && !adult;
        string[] names = [.. System.Linq.Enumerable.Select(models, model => model.Name), hidden ? OrbiterOwn : name];
        var picked = config.Model == OwnModels.Id && !hidden ? models.Length : Math.Max(0, Array.IndexOf(models, OrbiterModels.Of(config.Model)));
        return (models, names, picked, config.OwnModel.Length > 0 && !hidden);
    }

    /// <summary> The name of the user's own model in the Model list: the one its .json gives, marked as theirs where one of Entwine's has it too. </summary>
    private string OrbiterOwnName(string path, OrbiterModel[] models)
    {
        if (orbiterOwnFor != path || Environment.TickCount64 - orbiterOwnReadAt >= OrbiterOwnReadMs)
        {
            var name = OwnModels.NameOf(path);
            if (System.Array.Exists(models, model => string.Equals(model.Name, name, System.StringComparison.OrdinalIgnoreCase)) || name == OrbiterOwn)
                name += " (yours)";
            (orbiterOwnFor, orbiterOwnName, orbiterOwnAdult, orbiterOwnReadAt) = (path, name, OrbiterModels.OwnIsAdult(path), Environment.TickCount64);
        }

        return orbiterOwnName;
    }

    private void DrawOrbiterFileRow(OrbiterConfig config)
    {
        var (scale, frame) = (Theme.Scale, ImGui.GetFrameHeight());
        var width = Ui.RowControl - frame - 4f * scale;
        Ui.BeginRow("File", "Your own model: an .obj file in metres, standing on its base with its tip up. A .json of the same name beside it may say how it goes in and its own look.", Ui.RowControl);
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.FrameBg));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetColorU32(ImGuiCol.FrameBgHovered));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetColorU32(ImGuiCol.FrameBgActive));
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0f, 0.5f));
        var name = config.OwnModel.Length > 0 ? Path.GetFileName(config.OwnModel) : "none picked";
        if (ImGui.Button($"{Ui.Fit(name, width - ImGui.GetStyle().FramePadding.X * 2f)}##orbiterfile", new Vector2(width, frame)))
            OpenOrbiterFile(config);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered() && config.OwnModel.Length > 0)
            Ui.Tooltip(config.OwnModel);

        ImGui.SameLine(0f, 4f * scale);
        if (Ui.IconButton("orbiter-browse", FontAwesomeIcon.FolderOpen, "Pick a file."))
            OpenOrbiterFile(config);
        Ui.EndRow();
    }

    private void OpenOrbiterFile(OrbiterConfig config)
    {
        orbiterFiles ??= new FileDialogManager();
        var start = config.OwnModel.Length > 0 ? Path.GetDirectoryName(config.OwnModel) : null;
        orbiterFiles.OpenFileDialog("Pick your own model", "Models{.obj}", (picked, files) =>
        {
            if (!picked || files.Count == 0 || files[0] is not { Length: > 0 } file)
                return;

            (config.Model, config.OwnModel) = (OwnModels.Id, file);
            config.Sanitize();
            Config.Save();
        }, 1, start, false);
    }
}
