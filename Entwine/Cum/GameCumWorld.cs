using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Cum;

/// <summary> The real game behind ICumWorld: this frame's bodies with their skin, penis tip, openings and eyes,
/// and the floor under them. </summary>
internal sealed class GameCumWorld : ICumWorld
{
    /// <summary> What is kept of one body from frame to frame. </summary>
    private sealed class Kept
    {
        public WholeSkin? Skin, Rough;
        public PoseEditor? RoughFor;
        public int Version = 1;
        public float Skinless;
        public long Seen;

        /// <summary> The skin's points cum does not stay on (<see cref="AnyMark"/>, <see cref="OwnMark"/>), made once per skin and plugs. </summary>
        public byte[] Excluded = [];
        public WholeSkin? ExcludedFor;
        public int ExcludedPlugs = -1;

        /// <summary> The skin's points carried by the penis's last two bones, for where its tip really is. </summary>
        public int[] TipPoints = [];
        public WholeSkin? TipFor;
        public PlugState? TipPlug;

        /// <summary> How far the skin reaches from the body's root at rest, in model space. </summary>
        public float Reach = 1.3f;
        public WholeSkin? ReachFor;

        /// <summary> The skin point at the front of the bottom of the chin, where what runs down it drips off; -1 for none. </summary>
        public int Chin = -1;
        public WholeSkin? ChinFor;
    }

    /// <summary> One body this frame. </summary>
    private struct Slot
    {
        public Member Member;
        public PoseEditor Editor;
        public Kept Kept;
        public CumWho Who;
        public CumBody Body;
        public string Name;
        public long Begun, Posed;
        public bool BegunOk, PosedOk;
    }

    private readonly CumFloor floor;
    private readonly Slot[] slots = new Slot[CumSim.MostBodies];
    private readonly Dictionary<Member, Kept> kept = new(ReferenceEqualityComparer.Instance);
    private readonly List<Member> stale = new();
    private int count;
    private long frame;

    public GameCumWorld(CumFloor floor) => this.floor = floor;

    /// <summary> What is kept of a body not seen for this many frames is let go, looked for every <see cref="PruneEvery"/> frames. </summary>
    public const int KeptFrames = 600, PruneEvery = 300;

    /// <summary> Starts a frame: no bodies yet. <paramref name="dt"/> in seconds. </summary>
    public void Begin(float dt)
    {
        frame++;
        count = 0;
        this.dt = dt;
        if (frame % PruneEvery != 0 || kept.Count == 0)
            return;

        stale.Clear();
        foreach (var (member, body) in kept)
        {
            if (frame - body.Seen > KeptFrames)
                stale.Add(member);
        }

        foreach (var member in stale)
            kept.Remove(member);
    }

    /// <summary> Cum is off: nothing of any body is kept. </summary>
    public void Clear()
    {
        kept.Clear();
        Array.Clear(slots);
        count = 0;
    }

    private float dt;

    /// <summary> Adds a body for this frame; false when it has no pose or the list is full. </summary>
    public bool Add(Member member, string name, in CumWho who)
    {
        if (count >= slots.Length || member.Editor is not { Ready: true } editor || who.Key == 0)
            return false;

        if (!kept.TryGetValue(member, out var body))
            kept[member] = body = new Kept();
        body.Seen = frame;
        Choose(member, editor, body);

        var scale = editor.RootScale;
        var size = Math.Clamp((scale.X + scale.Y + scale.Z) / 3f, 0.3f, 3f);
        slots[count++] = new Slot
        {
            Member = member, Editor = editor, Kept = body, Who = who, Name = name,
            Body = new CumBody(who.Key, editor.RootPosition, ReachOf(body) * size + 0.1f, size),
            Begun = -1, Posed = -1,
        };
        return true;
    }

    /// <summary> The body at a place this frame, for whoever steps the cum. </summary>
    public Member MemberAt(int body) => slots[body].Member;

    public string NameAt(int body) => slots[body].Name;

    public ref readonly CumWho WhoAt(int body) => ref slots[body].Who;

    /// <summary> The place of a body this frame; -1 for none. </summary>
    public int IndexOf(Member member)
    {
        for (var b = 0; b < count; b++)
        {
            if (ReferenceEquals(slots[b].Member, member))
                return b;
        }

        return -1;
    }

    /// <summary> The place of a body this frame by its key; -1 for none. </summary>
    public int IndexOf(ulong key)
    {
        for (var b = 0; b < count; b++)
        {
            if (slots[b].Who.Key == key)
                return b;
        }

        return -1;
    }

    /// <summary> Picks the skin to use for a body: its real one, or rough capsules while its models cannot be read.
    /// While a new skin loads it keeps the old one. </summary>
    private void Choose(Member member, PoseEditor editor, Kept body)
    {
        var skin = member.Surface?.WholeSkin;
        if (skin == null)
        {
            if (!ReferenceEquals(body.RoughFor, editor))
                (body.Rough, body.RoughFor) = (WholeSkin.FromCapsules(editor), editor);
            skin = body.Rough;
        }

        if (ReferenceEquals(skin, body.Skin))
        {
            body.Skinless = 0f;
            return;
        }

        if (body.Skin is { } old)
        {
            if (skin == null)
            {
                body.Skinless += dt;
                if (body.Skinless <= 2f)
                    return;
            }
            else if (skin.Rough && !old.Rough)
            {
                return;
            }
        }

        body.Skin = skin;
        body.Skinless = 0f;
        body.Version++;
    }

    private static float ReachOf(Kept body)
    {
        if (body.Skin is not { } skin || ReferenceEquals(body.ReachFor, skin))
            return body.Reach;

        var most = 0f;
        foreach (var rest in skin.RestAt)
        {
            if (float.IsFinite(rest.X + rest.Y + rest.Z))
                most = MathF.Max(most, rest.LengthSquared());
        }

        (body.Reach, body.ReachFor) = (most > 0f ? MathF.Sqrt(most) : 1.3f, skin);
        return body.Reach;
    }

    // ---- ICumWorld ----

    public int Bodies => count;

    public CumBody BodyAt(int body) => slots[body].Body;

    public bool Takes(int body, ulong shooter)
    {
        if (slots[body].Kept.Skin == null)
            return false;

        var from = IndexOf(shooter);
        return from >= 0 && CumConsent.Takes(slots[body].Who, slots[from].Who);
    }

    /// <summary> How far the cum of somebody who is not here any more may go on the user: what they left behind still goes by it. </summary>
    public Func<ulong, Pairing.PairCum>? Gone;

    public Pairing.PairCum UpTo(int body, ulong shooter)
    {
        var from = IndexOf(shooter);
        return from >= 0 ? CumConsent.UpTo(slots[body].Who, slots[from].Who) : slots[body].Who.Local && Gone != null ? Gone(shooter) : Pairing.PairCum.Anywhere;
    }

    public bool OnFace(int body, int point)
    {
        ref var slot = ref slots[body];
        if (slot.Kept.Skin is not { } skin || point < 0 || point >= skin.Count)
            return false;

        var marks = ExcludedOf(ref slot, skin);
        return point < marks.Length && (marks[point] & FaceMark) != 0;
    }

    public bool BeginSkin(int body)
    {
        ref var slot = ref slots[body];
        if (slot.Begun != frame)
        {
            slot.Begun = frame;
            slot.BegunOk = slot.Kept.Skin is { } skin && skin.Begin(slot.Editor);
        }

        return slot.BegunOk;
    }

    public bool PoseSkin(int body)
    {
        ref var slot = ref slots[body];
        if (!BeginSkin(body))
            return false;

        if (slot.Posed != frame)
        {
            slot.Posed = frame;
            slot.Kept.Skin!.PoseAll();
            slot.PosedOk = slot.Kept.Skin.Posed;
        }

        return slot.PosedOk;
    }

    public int Hit(int body, Vector3 from, Vector3 to, float radius, ulong shooter, out float along)
    {
        along = 0f;
        ref var slot = ref slots[body];
        if (slot.Kept.Skin is not { } skin)
            return -1;

        return skin.Hit(from, to, radius, out along, ExcludedOf(ref slot, skin), Marks(in slot, shooter));
    }

    public bool PointAt(int body, int point, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (default, Vector3.UnitY);
        return slots[body].Kept.Skin?.PointAt(point, out at, out normal) ?? false;
    }

    public int Nearest(int body, Vector3 at, float within, Vector3 facing) => slots[body].Kept.Skin?.Nearest(at, within, facing) ?? -1;

    public int NearestFor(int body, Vector3 at, float within, Vector3 facing, ulong shooter)
    {
        ref var slot = ref slots[body];
        return slot.Kept.Skin is { } skin ? skin.Nearest(at, within, facing, ExcludedOf(ref slot, skin), StaysOff(body, shooter)) : -1;
    }

    public float Under(int body, Vector3 at, Vector3 facing, float deepest, int own, ulong shooter)
    {
        ref var slot = ref slots[body];
        return slot.Kept.Skin is { } skin ? skin.Under(at, facing, deepest, own, ExcludedOf(ref slot, skin), (byte)(Marks(in slot, shooter) | UnderMark)) : 0f;
    }

    public int Beside(int body, int point)
        => slots[body].Kept.Skin is { } skin && point >= 0 && point < skin.Count && skin.Around.Length == skin.Count * WholeSkin.AroundEach ? skin.Around[point * WholeSkin.AroundEach] : -1;

    public int Toward(int body, int point, Vector3 target) => slots[body].Kept.Skin?.Toward(point, target) ?? point;

    public bool Excluded(int body, int point, ulong shooter)
    {
        ref var slot = ref slots[body];
        if (slot.Kept.Skin is not { } skin || point < 0 || point >= skin.Count)
            return false;

        var excluded = ExcludedOf(ref slot, skin);
        return point < excluded.Length && (excluded[point] & StaysOff(body, shooter)) != 0;
    }

    /// <summary> Marks on skin points. Any: no cum stays (hair, tail). Own: the body's own cum does not stay (penis, balls).
    /// Under: cum lands here, but it lifts nothing beside it (tongue). Face: the head and what is on it, for cum that may not go there. </summary>
    private const byte AnyMark = 1, OwnMark = 2, UnderMark = 4, FaceMark = 8;

    /// <summary> The marks of the skin a shooter's cum is never laid on: what it goes through, and the face where it may not go there. </summary>
    private byte StaysOff(int body, ulong shooter)
        => (byte)(Marks(in slots[body], shooter) | (UpTo(body, shooter) < Pairing.PairCum.Anywhere ? FaceMark : 0));

    /// <summary> The marks a shooter's cum goes through on this body: its own penis and balls only when it is the shooter's own body. </summary>
    private static byte Marks(in Slot slot, ulong shooter) => slot.Who.Key == shooter ? (byte)(AnyMark | OwnMark) : AnyMark;

    private static byte[] ExcludedOf(ref Slot slot, WholeSkin skin)
    {
        if (!ReferenceEquals(slot.Kept.ExcludedFor, skin) || slot.Kept.ExcludedPlugs != slot.Member.Plugs.Count)
            MarkExcluded(slot.Member, slot.Kept, skin);
        return slot.Kept.Excluded;
    }

    /// <summary> Bone names cum does not stay on: hair and a tail; balls and a penis (only the shooter's own). The tongue's, that lift nothing. </summary>
    private static readonly string[] AnyStarts = ["j_kami", "n_sippo"], OwnStarts = ["iv_kougan", "iv_ochinko", "iv_funyachin"], UnderStarts = ["j_f_bero"];

    private static void MarkExcluded(Member member, Kept body, WholeSkin skin)
    {
        var bones = new byte[skin.Bones.Length];
        for (var b = 0; b < bones.Length; b++)
        {
            var name = skin.Bones[b];
            foreach (var start in AnyStarts)
                bones[b] |= name.StartsWith(start, StringComparison.Ordinal) ? AnyMark : (byte)0;
            foreach (var start in OwnStarts)
                bones[b] |= name.StartsWith(start, StringComparison.Ordinal) ? OwnMark : (byte)0;
            foreach (var start in UnderStarts)
                bones[b] |= name.StartsWith(start, StringComparison.Ordinal) ? UnderMark : (byte)0;
            bones[b] |= TouchSkin.OfHead(name) || name.StartsWith("n_ear", StringComparison.Ordinal) ? FaceMark : (byte)0;
            foreach (var plug in member.Plugs)
            {
                if (plug.Setup.Template == PartTemplates.Plug && Array.IndexOf(plug.Names, name) >= 0)
                    bones[b] |= OwnMark;
            }
        }

        var excluded = new byte[skin.Count];
        for (var v = 0; v < excluded.Length; v++)
        {
            var bone = skin.MainBone(v);
            excluded[v] = bone >= 0 && bone < bones.Length ? bones[bone] : (byte)0;
        }

        (body.Excluded, body.ExcludedFor, body.ExcludedPlugs) = (excluded, skin, member.Plugs.Count);
    }

    public int SkinVersion(int body) => slots[body].Kept.Version;

    public bool RestOf(int body, int point, out Vector3 rest, out int bone)
    {
        (rest, bone) = (default, 0);
        if (slots[body].Kept.Skin is not { } skin || point < 0 || point >= skin.Count)
            return false;

        (rest, bone) = (skin.RestAt[point], skin.BoneKeyOf(point));
        return true;
    }

    public int NearestAtRest(int body, Vector3 rest, int bone, float within) => slots[body].Kept.Skin?.NearestAtRest(rest, within, bone) ?? -1;

    public float FloorUnder(Vector3 at) => floor.Under(at);

    public bool TipOf(int body, out Vector3 at, out Vector3 way)
    {
        (at, way) = (default, Vector3.UnitZ);
        ref var slot = ref slots[body];
        if (slot.Who.NoAdult || PenisOf(slot.Member) is not { } plug || !BonesTip(plug, out at, out way))
            return false;

        at = OnItsSkin(body, plug, at, way) + way * TipOut;
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Where a squirt leaves the body's vagina and which way: out of it and toward the body's front, so it clears the thighs. </summary>
    public bool SquirtOf(int body, out Vector3 at, out Vector3 way)
    {
        (at, way) = (default, -Vector3.UnitY);
        if (!OpeningOf(body, 0, out var opening))
            return false;

        var front = slots[body].Editor.DirectionToWorld(BodyFrame.Of(slots[body].Editor).Front);
        front = float.IsFinite(front.X + front.Y + front.Z) && front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.Zero;
        var aim = opening.Out * CumSim.SquirtOut + front * CumSim.SquirtFront;
        way = aim.LengthSquared() > 1e-6f ? Vector3.Normalize(aim) : opening.Out;
        at = opening.At + opening.Out * 0.004f + front * 0.008f;
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Whether the body has a vagina switched on and found. Asked every frame, so it looks only: no opening is worked out. </summary>
    public bool HasVagina(int body)
    {
        foreach (var s in slots[body].Member.Sockets)
        {
            if (s.Found && s.Setup.Enabled && s.Setup.Template == PartTemplates.Vagina)
                return true;
        }

        return false;
    }

    /// <summary> A shot starts this far past the penis's own skin, in metres. </summary>
    public const float TipOut = 0.003f;

    /// <summary> How close to the front of the penis's skin points count as its end, in metres. </summary>
    public const float TipCap = 0.003f;

    /// <summary> The penis of a body: the one that is in, else its first one switched on that is found. </summary>
    public static PlugState? PenisOf(Member body)
    {
        var link = LinkEngine.IntimateLinkOf(body);
        if (link is { In: true, Gives: true, Socket.Enter.Plug: { } inside } && ReferenceEquals(inside.Owner, body))
            return inside;
        if (link is { Outside: true, Gives: true } && LinkEngine.OutsideOf(body) is { } lying)
            return lying;

        foreach (var plug in body.Plugs)
        {
            if (plug.Found && plug.Setup.Enabled && plug.Setup.Template == PartTemplates.Plug && plug.Count >= 2)
                return plug;
        }

        return null;
    }

    /// <summary> True for a body with a penis switched on and found. </summary>
    public static bool HasPenis(Member body) => PenisOf(body) != null;

    /// <summary> Where the tip of a penis is by its bones this frame and which way it points, in the world. </summary>
    private static bool BonesTip(PlugState plug, out Vector3 tip, out Vector3 way)
    {
        (tip, way) = (default, Vector3.UnitZ);
        if (!plug.Found || plug.Count < 2)
            return false;

        if (plug.Solved)
        {
            var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
            var d = plug.ChainWorld[n] - plug.ChainWorld[n - 1];
            if (d.LengthSquared() > 1e-8f && float.IsFinite(plug.ChainWorld[n].X))
            {
                (tip, way) = (plug.ChainWorld[n], Vector3.Normalize(d));
                return true;
            }
        }

        if (plug.Owner.Editor is not { Ready: true } editor)
            return false;

        var lastRef = plug.Chain[plug.Count - 1];
        var beforeRef = plug.Chain[plug.Count - 2];
        if (!lastRef.Valid || !beforeRef.Valid || !editor.TryGet(lastRef, out var last) || !editor.TryGet(beforeRef, out var before))
            return false;

        var bone = editor.ToWorld(last.Pos) - editor.ToWorld(before.Pos);
        var length = bone.Length();
        if (length < 1e-5f)
            return false;

        way = bone / length;
        tip = editor.ToWorld(last.Pos) + way * length * Math.Clamp(plug.Setup.TipLength, 0f, 3f);
        return float.IsFinite(tip.X + tip.Y + tip.Z);
    }

    /// <summary> The real end of the penis: the middle of the front of its skin.
    /// Falls back to where its bones put the tip when the skin gives nothing close to that. </summary>
    private Vector3 OnItsSkin(int body, PlugState plug, Vector3 tip, Vector3 way)
    {
        ref var slot = ref slots[body];
        if (slot.Kept.Skin is not { Rough: false } skin || plug.Count < 2 || plug.Names.Length < plug.Count || !BeginSkin(body))
            return tip;

        if (!ReferenceEquals(slot.Kept.TipFor, skin) || !ReferenceEquals(slot.Kept.TipPlug, plug))
            FindTipPoints(slot.Kept, skin, plug);

        var points = slot.Kept.TipPoints;
        var furthest = float.NegativeInfinity;
        foreach (var v in points)
        {
            if (skin.PointAt(v, out var at, out _))
                furthest = MathF.Max(furthest, Vector3.Dot(at - tip, way));
        }

        if (!float.IsFinite(furthest))
            return tip;

        var (sum, n) = (Vector3.Zero, 0);
        foreach (var v in points)
        {
            if (skin.PointAt(v, out var at, out _) && Vector3.Dot(at - tip, way) >= furthest - TipCap)
                (sum, n) = (sum + at, n + 1);
        }

        var piece = plug.Solved ? Vector3.Distance(plug.ChainWorld[Math.Min(plug.Count, plug.ChainWorld.Length - 1)], plug.ChainWorld[Math.Min(plug.Count, plug.ChainWorld.Length - 1) - 1]) : 0.025f;
        var end = n > 0 ? sum / n : tip;
        var moved = Vector3.Dot(end - tip, way);
        return moved < -piece || moved > 2.5f * piece ? tip : end;
    }

    private static void FindTipPoints(Kept body, WholeSkin skin, PlugState plug)
    {
        int last = -1, before = -1;
        for (var i = 0; i < skin.Bones.Length; i++)
        {
            if (skin.Bones[i] == plug.Names[plug.Count - 1])
                last = i;
            else if (skin.Bones[i] == plug.Names[plug.Count - 2])
                before = i;
        }

        var found = new List<int>();
        if (last >= 0 || before >= 0)
        {
            for (var v = 0; v < skin.Count; v++)
            {
                var bone = skin.MainBone(v);
                if (bone >= 0 && (bone == last || bone == before))
                    found.Add(v);
            }
        }

        (body.TipPoints, body.TipFor, body.TipPlug) = (found.ToArray(), skin, plug);
    }

    public bool OpeningOf(int body, int socket, out CumOpening opening)
    {
        opening = default;
        var template = socket == 0 ? PartTemplates.Vagina : socket == 1 ? PartTemplates.Anus : socket == CumSim.Mouth ? PartTemplates.Mouth : null;
        if (template == null || slots[body].Who.NoAdult)
            return false;

        foreach (var s in slots[body].Member.Sockets)
        {
            if (!s.Found || !s.Setup.Enabled || s.Setup.Template != template)
                continue;

            var depth = s.Enter.Plug != null && !s.Enter.Light ? MathF.Max(s.Enter.Depth, 0f) : 0f;
            var by = depth > 0f ? InBy(s.Enter.Plug!) : 0UL;
            if (socket == CumSim.Mouth)
                return MouthOf(body, depth, by, out opening);

            // Cum shows and leaves where the opening leads on inside, which need not be the spot plugs aim for.
            var outward = s.HasIntoBody && s.WorldIntoBody.LengthSquared() > 1e-6f ? -Vector3.Normalize(s.WorldIntoBody) : -Vector3.UnitY;
            var at = s.CanalWorld;
            var low = at + Down(outward) * Math.Clamp(LinkEngine.OpenHalfOf(s), 0.004f, 0.008f);
            for (var k = 0; k < s.RimCount && k < s.RimWorld.Length; k++)
            {
                if (float.IsFinite(s.RimWorld[k].Y) && (k == 0 || s.RimWorld[k].Y < low.Y))
                    low = s.RimWorld[k];
            }

            opening = new CumOpening(at, outward, low, depth, low, by);
            return float.IsFinite(at.X + at.Y + at.Z);
        }

        return false;
    }

    /// <summary> Whose penis a plug in an opening is: its body's key; <see cref="CumOpening.Other"/> for anything else. </summary>
    private ulong InBy(PlugState plug)
    {
        var b = IndexOf(plug.Owner);
        return b >= 0 && ReferenceEquals(PenisOf(plug.Owner), plug) ? slots[b].Who.Key : CumOpening.Other;
    }

    /// <summary> On a face of usual size, in metres: how far the front of the lower lip is ahead of its bones, and the skin of a corner beside its bone. </summary>
    public const float LipFront = 0.004f, CornerOut = 0.004f;

    /// <summary> Cheeks this far apart make a face of usual size, in model space. </summary>
    private const float UsualCheeks = 0.09f;

    /// <summary> The mouth as the lips are drawn this frame: the lower lip, the way the face looks,
    /// the bottom of the chin and the lower corner of the lips. </summary>
    private bool MouthOf(int body, float depth, ulong by, out CumOpening opening)
    {
        opening = default;
        var editor = slots[body].Editor;
        if (!Middle(editor, LinkEngine.LowerLips, out var lower))
            return false;

        var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
        var scale = BodyFrame.At(editor, LinkEngine.Cheeks[0], out var cheekL) && BodyFrame.At(editor, LinkEngine.Cheeks[1], out var cheekR)
            ? Math.Clamp(Vector3.Distance(cheekL, cheekR) / UsualCheeks, 0.6f, 1.6f)
            : 1f;

        var at = editor.ToWorld(lower + face.Front * (LipFront * scale));
        var front = Vector3.Normalize(editor.DirectionToWorld(face.Front));

        // The lower corner, its skin a little out from its bone and forward.
        var leak = at;
        var found = false;
        for (var side = 0; side < 2; side++)
        {
            if (!BodyFrame.At(editor, LinkEngine.Corners[side], out var corner))
                continue;

            var c = editor.ToWorld(corner + (side == 0 ? face.Side : -face.Side) * (CornerOut * scale) + face.Front * (0.5f * LipFront * scale));
            if (!found || c.Y < leak.Y)
                (leak, found) = (c, true);
        }

        var low = editor.ToWorld(lower - face.Up * (0.03f * scale) + face.Front * (0.5f * LipFront * scale));
        ref var slot = ref slots[body];
        if (slot.Kept.Skin is { Rough: false } skin && BeginSkin(body))
        {
            if (!ReferenceEquals(slot.Kept.ChinFor, skin))
                (slot.Kept.Chin, slot.Kept.ChinFor) = (FindChin(skin), skin);
            if (slot.Kept.Chin >= 0 && skin.PointAt(slot.Kept.Chin, out var chin, out var n) && float.IsFinite(chin.X + chin.Y + chin.Z))
                low = chin + n * 0.002f;
        }

        opening = new CumOpening(at, front, low, depth, leak, by);
        return float.IsFinite(at.X + at.Y + at.Z + front.X + leak.X + low.X);
    }

    /// <summary> The middle of the bones of these names the body has, in its model space. </summary>
    private static bool Middle(PoseEditor editor, string[] names, out Vector3 middle)
    {
        var (sum, n) = (Vector3.Zero, 0);
        foreach (var name in names)
        {
            if (BodyFrame.At(editor, name, out var at))
                (sum, n) = (sum + at, n + 1);
        }

        middle = n > 0 ? sum / n : default;
        return n > 0;
    }

    /// <summary> The skin point at the bottom front of the chin, where drips fall off.
    /// -1 when the skin has no such point. </summary>
    private static int FindChin(WholeSkin skin)
    {
        var mark = new bool[skin.Bones.Length];
        var lip = new bool[skin.Bones.Length];
        for (var b = 0; b < mark.Length; b++)
        {
            lip[b] = Array.IndexOf(LinkEngine.LowerLips, skin.Bones[b]) >= 0;
            mark[b] = lip[b] || skin.Bones[b] == "j_f_ago";
        }

        var (sum, n) = (Vector3.Zero, 0);
        for (var v = 0; v < skin.Count; v++)
        {
            var bone = skin.MainBone(v);
            if (bone >= 0 && bone < lip.Length && lip[bone])
                (sum, n) = (sum + skin.RestAt[v], n + 1);
        }

        if (n == 0)
            return -1;

        var middle = sum / n;
        var (best, chin) = (float.NegativeInfinity, -1);
        for (var v = 0; v < skin.Count; v++)
        {
            var bone = skin.MainBone(v);
            if (bone < 0 || bone >= mark.Length || !mark[bone])
                continue;

            var d = skin.RestAt[v] - middle;
            if (MathF.Abs(d.X) > 0.012f || d.Y > -0.008f || d.Y < -0.08f || d.Z < -0.035f)
                continue;

            var score = d.Z - d.Y;
            if (score > best)
                (best, chin) = (score, v);
        }

        return chin;
    }

    /// <summary> Down along the plane at right angles to <paramref name="axis"/>: where the bottom of an opening facing that way is. </summary>
    private static Vector3 Down(Vector3 axis)
    {
        var down = -Vector3.UnitY - axis * Vector3.Dot(-Vector3.UnitY, axis);
        return down.LengthSquared() > 1e-6f ? Vector3.Normalize(down) : CumSim.Across(axis);
    }

    private static readonly string[] EyeBones = ["j_f_eye_l", "j_f_eye_r"];

    public bool EyeAt(int body, int side, out Vector3 at)
    {
        at = default;
        var editor = slots[body].Editor;
        var bone = editor.Find(EyeBones[side & 1]);
        if (!bone.Valid || !editor.TryGet(bone, out var eye))
            return false;

        at = editor.ToWorld(eye.Pos);
        return float.IsFinite(at.X + at.Y + at.Z);
    }
}
