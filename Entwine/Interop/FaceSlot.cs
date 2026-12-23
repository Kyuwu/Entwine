using System;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Character = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Interop;

/// <summary> A character's face animation in the game, for the shut-eyes face of a kiss: read and played on this computer only, on the game's main thread in its update. </summary>
internal sealed unsafe class FaceSlot(Func<Member, bool, nint> bodyOf, Func<Member, bool> poseKept) : IFaceGame
{
    /// <summary> The animation slot the game plays faces in (FFXIVClientStructs: Facial = 2). </summary>
    private const int Facial = 2;

    public FaceAt Where(Member who, bool inGPose)
    {
        var actor = (GameObject*)bodyOf(who, inGPose);
        return actor == null || poseKept(who) ? FaceAt.Nowhere : new FaceAt((nint)actor, actor->ObjectIndex, actor->GetGameObjectId().Id, (nint)actor->DrawObject);
    }

    public nint Find(in FaceAt at)
    {
        var manager = GameObjectManager.Instance();
        if (manager == null || at.Index < 0 || at.Index >= manager->Objects.IndexSorted.Length)
            return 0;

        var actor = manager->Objects.IndexSorted[at.Index].Value;
        return actor != null && actor->GetGameObjectId().Id == at.Id ? (nint)actor : 0;
    }

    public bool TryRead(nint place, out ushort face, out bool plays)
    {
        face = 0;
        plays = false;
        var actor = (GameObject*)place;
        if (actor == null || actor->ObjectKind is not (ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion))
            return false;

        // Only a human body has the face the game's faces are made for.
        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase || ((CharacterBase*)draw)->GetModelType() != CharacterBase.ModelType.Human)
            return false;

        var timeline = &((Character*)actor)->Timeline;
        face = timeline->TimelineSequencer.TimelineIds[Facial];
        // A body a posing tool holds still (speed 0) would never show a face played now.
        plays = timeline->OverallSpeed > 0f;
        return true;
    }

    public void Play(nint place, ushort face) => ((Character*)place)->Timeline.TimelineSequencer.PlayTimeline(face);
}
