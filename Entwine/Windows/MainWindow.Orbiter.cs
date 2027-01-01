using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary> The little things that circle the user, in the list of the Companions tab and on a page of their own. </summary>
internal sealed partial class MainWindow
{
    internal const string OrbiterTitle = "Floating friends";

    private const string OrbiterHelp = "Little things that float round you, three at the most. Only you see them: your pairs don't. Needs Penumbra.";

    /// <summary> What the Model list shows for a model of the user's own before a file is picked. </summary>
    internal const string OrbiterOwn = "Your own...";

    private static readonly string[] OrbiterPlaces = ["Floating", "Hand"];

    private readonly string[] orbiterWhyNot = new string[OrbiterPlaces.Length];
    private FileDialogManager? orbiterFiles;

    /// <summary> The name the Model list gives the user's own model, whether it is one for adults, the file both were read for and when: read again once another is picked, and
    /// every other second, as its .json may say something else by then. </summary>
    private string orbiterOwnFor = string.Empty, orbiterOwnName = string.Empty;
    private bool orbiterOwnAdult;
    private long orbiterOwnReadAt;
    private const long OrbiterOwnReadMs = 2000;

    /// <summary> What one does just now. </summary>
    private static WhoState StateOf(OrbiterService friend, OrbiterView view, OrbiterConfig config)
    {
        if (!view.Out)
            return new WhoState(AtHome, AtHomeTip, Theme.Faint, Theme.Faint);

        var held = friend.InHand != null || friend.Pretend != null && config.Goes == OrbiterPlace.Hand;
        var (words, tip, ink) = !view.Shown ? view.Note.Length > 0 ? ("cannot be shown", view.Note, Theme.Warn) : ("appearing", "The game is making it.", Theme.Muted)
            : friend.IsIn ? ("in the round", "The intimate menu sent it there. It comes back when the round is over.", Theme.Lilac)
            : held ? ("in your hand", "It lies in a hand of yours, or floats just over it.", Theme.Blue) : ("floats round you", "It goes round you. Only you see it.", Theme.Blue);
        return new WhoState(words, tip, ink, view.Shown ? Theme.Good : Theme.Warn);
    }

    private const string FriendDismissTip = "Sends it away. It stays in the list.", FriendSummonTip = "Comes floating round you. Only you see it.";

    private static WhoFace FaceOf(string name, OrbiterConfig config, bool lively)
        => new(name, config.Model == OrbiterModels.All[0].Id ? FontAwesomeIcon.Heart : FontAwesomeIcon.Meteor, Theme.Pink, lively);

    /// <summary> One of the list. </summary>
    private void DrawFriendRow(OrbiterGroup friends, int which, bool first, bool wide)
    {
        if (first && GuideMarks.TakeScroll("friend-summon"))
            ImGui.SetScrollHereY(0.5f);
        var (friend, config) = (friends[which], friends.ConfigOf(which));
        var view = friend.View();
        var (opens, pressed, _) = WhoRow(FaceOf(friends.NameOf(which), config, view.Out), InList(StateOf(friend, view, config)), wide && who.Open == Topic.Friend && friendOpen == which,
            view.Out ? DismissLabel : SummonLabel, view.Out ? FriendDismissTip : FriendSummonTip);
        if (first)
            GuideMarks.Rect("friend-summon", whoButton.Min, whoButton.Max);
        if (opens)
            ShowFriend(which);
        if (pressed)
            SummonOrDismiss(friend, view.Out);
    }

    private static void SummonOrDismiss(OrbiterService friend, bool isOut)
    {
        if (isOut)
            friend.Dismiss();
        else
            friend.Summon();
    }

    /// <summary> Everything about one of them on its page: its look and where it is, or how it floats. </summary>
    private void DrawFriendDetails(int which, bool back) => friendPart.Draw(friendPage, part => DrawFriendPart(which, back, part));

    private void DrawFriendPart(int which, bool back, int part)
    {
        if (plugin.Orbiters is not { } friends)
            return;

        var (service, config, scale) = (friends[which], friends.ConfigOf(which), Theme.Scale);
        var view = service.View();
        ImGui.PushID("friend");
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 4f * scale));
        if (!Ui.BeginCard("orbiter", variant: part + 1))
        {
            TopicPages.End();
            ImGui.PopID();
            return;
        }

        if (PageTop(FaceOf(friends.NameOf(which), config, view.Out), StateOf(service, view, config), string.Empty, string.Empty, view.Out ? DismissLabel : SummonLabel,
                view.Out ? FriendDismissTip : FriendSummonTip, string.Empty, back).Pressed)
            SummonOrDismiss(service, view.Out);
        var next = PageParts("friend-parts", part, FriendPages, FriendIcons, FriendPageTips);
        if (next != part)
            friendPage = next;

        if (Part(FriendPages, 0, part))
        {
            // Into an opening the intimate menu sends it, with adult content and intimate mode on, and only a model that says how it goes in.
            var adult = Config.AdultContent && Config.IntimateMode && service.GoesIn;
            Ui.BeginRow("Where", OrbiterWhereHelp + (adult ? " In a round the intimate menu can send it into you." : string.Empty), Ui.RowControl);
            var place = config.Goes == OrbiterPlace.Hand ? 1 : 0;
            for (var i = 0; i < OrbiterPlaces.Length; i++)
                orbiterWhyNot[i] = friends.WhyNot(which, (OrbiterPlace)i);
            var sent = Ui.PickBar("orbiter-where", place, OrbiterPlaces, Ui.RowControl, orbiterWhyNot);
            Ui.EndRow();
            if (sent >= 0 && sent != place)
                friends.Send(which, (OrbiterPlace)sent);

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
            var size = config.Size;
            if (Ui.SliderRow("Its size", "Times its usual size.", ref size, OrbiterConfig.SizeLeast, OrbiterConfig.SizeMost, "%.1f x", OrbiterConfig.SizeUsual, out var done))
                config.Size = size;
            Saved(done);
            if (DeleteButton(config, "Deletes this floating friend. New brings another."))
            {
                friends.Remove(which);
                who.Open = Topic.Home;
            }
        }

        if (Part(FriendPages, 1, part))
        {
            var (distance, height, speed) = (config.Distance, config.Height, config.Speed);
            if (Ui.SliderRow("How far out", "How far from you it goes round.", ref distance, OrbiterConfig.DistanceLeast, OrbiterConfig.DistanceMost, "%.2f m", OrbiterConfig.DistanceUsual, out var done))
                config.Distance = distance;
            Saved(done);
            if (Ui.SliderRow("How high", "How far above your chest.", ref height, OrbiterConfig.HeightLeast, OrbiterConfig.HeightMost, "%.2f m", OrbiterConfig.HeightUsual, out done))
                config.Height = height;
            Saved(done);
            if (Ui.SliderRow("How fast", "Times its usual pace: once round you in seven seconds.", ref speed, OrbiterConfig.SpeedLeast, OrbiterConfig.SpeedMost, "%.1f x", OrbiterConfig.SpeedUsual, out done))
                config.Speed = speed;
            Saved(done);
        }

        // Under the rows, so they stay where they are as it comes and goes.
        if (view.Out && config.Goes == OrbiterPlace.Hand && !Config.Works)
            Ui.Wrapped(Config.Enabled ? Config.OffWords : "Switch Entwine on, and it comes to your hand.", Theme.Muted);
        if (view.Note.Length > 0)
            Ui.Wrapped(view.Note, Theme.Warn);
        TopicPages.End();
        ImGui.PopID();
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
    internal const string OrbiterModelHelp = "What floats round you. Your own is an .obj file on this computer, and is never sent.";
    internal const string OrbiterWhereHelp = "Floating round you, or in a hand of yours that is free.";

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
        Ui.BeginRow("File", "An .obj file in metres, base down and tip up. A .json of the same name may say how it goes in and how it looks.", Ui.RowControl);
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
