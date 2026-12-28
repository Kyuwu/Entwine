using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Tests;

namespace Entwine.WebPreview;

/// <summary> The Animations tab on the stage: Entwine's own animations, as there are no mods here, laid on the two by the plugin's own layer for that. Mira always says yes. </summary>
internal sealed class StageAnims : IAnimStage
{
    private static readonly AnimPerson Mira = new(Stage.Friend, AnimJoins.SaysYes, Stage.Friend);

    private readonly AnimLayer layer;
    private readonly ClipBody made = Bones();
    private readonly Dictionary<string, IReadOnlyList<PreviewClip>> clips = new(StringComparer.Ordinal);
    private readonly AnimTile[] given;
    private readonly HashSet<string> hearts = ["Slow dance"], swapped = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, int), BoneMotion> movements = new();
    private IReadOnlyList<AnimTile> tiles = [];
    private string[] who = [];
    private bool begins;

    /// <summary> The two are to stand on one spot, or apart again; and whether they are there. </summary>
    public required Action Gather, Part;
    public required Func<bool> There;

    /// <summary> How many were begun. </summary>
    public int Begun { get; private set; }

    public StageAnims(AnimLayer layer)
    {
        this.layer = layer;
        // Not those for a chair: there is none on the stage. Nor the rude one: this is the front page.
        given = [.. OwnAnims.Tiles.Where(tile => tile.Anim.Place != AnimPlace.Chair && tile.Name is not ("Couch cuddle" or "Middle finger")).Select(Sorted)];
        Sort();
    }

    /// <summary> Those for two are cuddles here, in folders as everybody has them. </summary>
    private AnimTile Sorted(AnimTile tile)
    {
        var shown = clips[tile.Id] = OwnAnims.Clips(tile.Name, tile.People, _ => made)!;
        var anim = tile.Anim with { Mod = "stage" };
        return tile with { Anim = anim, Kind = tile.Solo ? tile.Kind : AnimKind.Of(tile.Anim.Place, false, shown) };
    }

    /// <summary> The bones of the body on the stage, as a movement for them is made on. </summary>
    private static ClipBody Bones()
    {
        using var body = Mannequin.Skeleton();
        var bones = body.Partials[0].Bones;
        return new ClipBody
        {
            Model = Model, Names = [.. bones.Select(b => b.Name)], Parents = [.. bones.Select(b => (int)b.Parent)],
            Rest = [.. bones.Select(b => new QsTransform(new Vector4(b.Pos - (b.Parent < 0 ? Vector3.Zero : bones[b.Parent].Pos), 0f), Quaternion.Identity, Vector4.One))],
        };
    }

    /// <summary> Both are this body, by the game's numbers. </summary>
    public const int Model = 101;

    private void Sort() => tiles = [.. given.OrderBy(tile => hearts.Contains(tile.Name) ? 0 : 1)];

    private BoneMotion Movement(AnimTile tile, int person)
    {
        if (movements.TryGetValue((tile.Name, person), out var kept))
            return kept;
        var own = OwnAnims.Make(tile.Name, person, made, tile.Solo ? null : made)!;
        return movements[(tile.Name, person)] = BoneMotion.Make(own.Clip, own, made, adult: false)!;
    }

    /// <summary> Every frame, before the plugin's. </summary>
    public void Step()
    {
        if (!begins || Now is not { } tile || !There())
            return;

        var two = !tile.Solo && With.Joins != AnimJoins.Alone;
        if (who.Length == 0)
        {
            who = two ? [Stage.You, Stage.Friend] : [Stage.You];
            layer.Ask(who);
            return;
        }

        if (layer.TakeSeen() is not { } bodies)
            return;

        var mine = Mine(tile);
        var roles = bodies.Select((body, i) => new AnimRole(Movement(tile, i == 0 ? mine : 1 - mine), made, body.Bones, body.Size, true)).ToArray();
        begins = false;
        if (FittedMotion.For(roles) is not { } cast)
        {
            (Now, State, Words) = (null, AnimState.Nothing, string.Empty);
            return;
        }

        layer.Begin(cast, who, bodies);
        State = AnimState.Playing;
        Begun++;
        Lately = [tile, .. Lately.Where(t => t.Id != tile.Id).Take(IAnimStage.MostLately - 1)];
        Say();
    }

    /// <summary> It is over as somebody goes elsewhere. </summary>
    public void Ends()
    {
        if (Now == null)
            return;

        (Now, State, begins, who) = (null, AnimState.Nothing, false, []);
        layer.Stop();
        Say();
    }

    public bool Ready => true;
    public float Progress => 1f;
    public string Problem => string.Empty;
    public IReadOnlyList<AnimTile> Tiles => tiles;
    public IReadOnlyList<AnimTile> Lately { get; private set; } = [];
    public IReadOnlyList<PreviewClip>? Preview(AnimTile tile) => clips.GetValueOrDefault(tile.Id);
    public int Mine(AnimTile tile) => !tile.Solo && swapped.Contains(tile.Id) ? 1 : 0;

    /// <summary> Aria, whom the visitor plays, is the pink one on this stage. </summary>
    public bool Gives(AnimTile? tile) => false;
    public IReadOnlyList<AnimPerson> People { get; } = [Mira, AnimPerson.Nobody];
    public AnimPerson With { get; private set; } = Mira;
    public string WhyNotWith(AnimPerson person) => string.Empty;
    public string WhyNot(AnimTile tile) => string.Empty;
    public string Note(AnimTile tile) => string.Empty;
    public string ShareNote => string.Empty;
    public AnimTile? Now { get; private set; }
    public AnimState State { get; private set; }
    public string Words { get; private set; } = string.Empty;
    /// <summary> There is no Penumbra here, so nothing to pick. </summary>
    public TileChoice? Choices(AnimTile tile) => null;
    public string Pick(AnimTile tile, AnimSetting setting, AnimOption option) => string.Empty;

    public bool Loved(AnimTile tile) => hearts.Contains(tile.Name);

    public void Pick(AnimPerson person)
    {
        if (person == With)
            return;
        if (Now is { Solo: false })
            Stop();
        With = person;
    }

    public void Play(string name) => Play(given.First(tile => tile.Name == name));

    public void Play(AnimTile tile)
    {
        if (ReferenceEquals(tile, Now))
            return;

        (Now, State, begins, who) = (tile, AnimState.Waiting, true, []);
        if (tile.Solo || With.Joins == AnimJoins.Alone)
            Part();
        else
            Gather();
        Say();
    }

    public void Stop()
    {
        if (Now == null)
            return;
        Ends();
        Part();
    }

    public void Swap()
    {
        if (Now is not { Solo: false } tile)
            return;
        if (!swapped.Remove(tile.Id))
            swapped.Add(tile.Id);
        (begins, who) = (true, []);
    }

    public void Love(AnimTile tile, bool loved)
    {
        if (loved)
            hearts.Add(tile.Name);
        else
            hearts.Remove(tile.Name);
        Sort();
    }

    private void Say() => Words = Now is not { } now ? string.Empty
        : State == AnimState.Waiting ? $"Waiting for {With.First}"
        : now.Solo || With.Joins == AnimJoins.Alone ? now.Name : $"{now.Name} with {With.Name}";
}
