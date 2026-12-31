using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Windows;

internal sealed partial class MainWindow
{
    /// <summary> For the offline checks only: while not null, the Overview tab writes here what it showed. </summary>
    internal static OverviewSeen? OverviewSeenNow { get; set; }

    /// <summary> What the Overview tab drew in one frame. </summary>
    internal sealed class OverviewSeen
    {
        public bool PairCard;
        /// <summary> The card says that switching pairing on goes on with anyone near. </summary>
        public bool PairPublic;
        public string PairButton = string.Empty, PairLine = string.Empty, LeftOut = string.Empty;

        /// <summary> The large card, the tiles, and what is open under them: one, or the two of a tile. </summary>
        public readonly PersonSeen Now = new();
        public readonly List<TileSeen> Tiles = new();
        public readonly List<PersonSeen> Open = new();
        public readonly List<AskSeen> Asks = new();

        /// <summary> The user's own line: who, the switches, what they do, and where Add someone is. </summary>
        public string Own = string.Empty, Role = string.Empty;
        public Vector2 RoleAt, AddAt;
        public bool RoleWarns;
        public readonly List<(string Label, bool On, Vector2 At)> Chips = new();

        /// <summary> The open list of what the user holds: its rows with where the plug's switch is, Push out, and what others hold. </summary>
        public readonly List<(string Name, string Words, bool Plug, Vector2 At)> HeldRows = new();
        public readonly List<(string Name, string Words)> HeldOthers = new();
        public Vector2 PushAt;

        /// <summary> The room between the button of what the user holds and what they do, in pixels. </summary>
        public float OwnGap = float.NaN;
        public bool PushMay;
        public string PushWhy = string.Empty;

        /// <summary> The quiet lines at the end. </summary>
        public readonly List<string> Aside = new();
        public string Paused = string.Empty;
        public Vector2 PausedAt;

        internal readonly record struct TileSeen(string Name, string Words, Vector2 At, bool Wrong, bool Home, bool Open);

        internal readonly record struct AskSeen(string Title, string Words, Vector2 NoAt, Vector2 YesAt);

        /// <summary> Somebody with what there is to do with them. </summary>
        internal sealed class PersonSeen
        {
            public string Name = string.Empty, Line = string.Empty, Picture = string.Empty, Story = string.Empty, Off = string.Empty, Why = string.Empty, WhyButton = string.Empty, Out = string.Empty;
            public bool PictureThere, Edit;
            public float Height;
            public Vector2 MenuAt;

            /// <summary> For a pair: the entry of their menu that opens the page about the two, and where it and Pause were while the menu was open. </summary>
            public string May = string.Empty;
            public Vector2 PauseAt, MayAt;

            /// <summary> What they do, what goes on with the user, and the buttons in their order. </summary>
            public readonly List<string> Pills = new(), On = new();
            public readonly List<(string Label, bool May, Vector2 At)> Buttons = new();

            /// <summary> The button that was drawn last is this one. </summary>
            public void Saw(string label, bool may = true) => Buttons.Add((label, may, Middle()));
        }
    }
}
