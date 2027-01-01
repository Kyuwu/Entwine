using System;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Portraits;

/// <summary> A picture on the graphics card: there is none in a browser. </summary>
internal sealed class BodyPicture;

/// <summary> Stands in for what paints real bodies on the game's graphics card: here the previews are figures of bones. </summary>
internal sealed class BodyPictures(Func<nint> _) : IBodyPictures, IDisposable
{
    public string? Folder { get; init; }
    public Func<string, bool> Keeps { get; init; } = static _ => false;
    public bool Works => false;

    public AnimBody? BodyOf(string name) => null;

    public void Knows(string name, AnimBody body)
    {
    }

    public unsafe void See(string name, GameObject* actor, (SurfaceJob Job, string? Table)? shown)
    {
    }

    public void Tick()
    {
    }

    public void Forget(string name, string? now = null)
    {
    }

    public bool Paint(BodyFigure figure, BodyScene scene, Vector2 room, float scale, float time, in BodyLight light) => false;

    public bool Paint(BodyFigure figure, PairSitting two, in BodyCamera camera, Vector2 room, in BodyLight light) => false;

    public bool Paint(BodyFigure figure, FaceSitting one, Vector2 room, in BodyLight light) => false;

    public nint Shown(BodyFigure figure) => 0;

    public void Drop(BodyFigure figure)
    {
    }

    public void Dispose()
    {
    }
}
