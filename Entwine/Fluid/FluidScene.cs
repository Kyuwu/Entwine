using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace Entwine.Fluid;

/// <summary>
/// Cum in the scene of intimate mode: a shot from the tip of the penis that is out with each pulse of a climax, what fills an opening with a climax inside
/// and then seeps out round the penis, gushes out as it comes out and drips for a while after, and the two bodies' skin and the floor it all lands on.
/// Both screens run this alike from what they already share (the climax's pulses, who gives, what is in where), each body's cum in its owner's look.
/// </summary>
internal sealed class FluidScene : IFluidWorld, IDisposable
{
    /// <summary> The two looks a drop can have: the user's own cum, and the partner's. </summary>
    public const byte Own = 0, Theirs = 1;

    private const int BodyCount = 2;

    public FluidSim Sim { get; private set; }

    private readonly Member?[] bodies = new Member?[BodyCount];
    private readonly FluidSkin?[] skins = new FluidSkin?[BodyCount];
    private readonly Dictionary<Member, (FluidSkin? Skin, PoseEditor Editor)> rough = new();
    private readonly bool[] wholeFor = new bool[BodyCount];

    // A body whose skin was measured anew this frame: the drops on it are put on the new one once it is placed. How long a body has had no skin, in seconds.
    private readonly bool[] reattach = new bool[BodyCount];
    private readonly float[] skinless = new float[BodyCount];
    private Member? lastPartner;
    private readonly PulseCues cues = new();
    private readonly List<Spurt> spurts = new();
    private readonly List<Fill> fills = new();
    private readonly Dictionary<(int, int, int), float> floors = new();
    private readonly Random random = new();

    /// <summary> Each look as it is now: the user's from the settings, the partner's as their screen said. </summary>
    public readonly FluidLook[] Looks = new FluidLook[2];

    /// <summary> Drawn this frame: cum shown at all, and each look by itself. </summary>
    public bool Showing { get; private set; }
    public readonly bool[] LookShown = new bool[2];

    private byte cleans;
    private byte partnerCleans = 255;
    private int capacity;

    /// <summary> Why cum is off for the rest of the session after an error in it (null while it works); set by the deformer. </summary>
    public string? Fault { get; set; }

    private string? quiet = "off";

    /// <summary> For the settings: what the last frame did (put into words only when asked). </summary>
    public string Status => Fault != null ? $"Off after an error: {Fault}" : quiet ?? $"{Sim.Flying} flying, {Sim.OnSkin} on skin, {Sim.OnFloor} on the floor; {spurts.Count} shots, {fills.Count} filled; skin {SkinWord(0)} / {SkinWord(1)}";

    private sealed class Spurt
    {
        public PlugState Plug = null!;
        public byte Owner;
        public float T, For, Speed, Rate, Radius, Carry, Stays;
        public int Last = -1, LastGeneration, SkipBody = -1;

        /// <summary> How far off the penis's line it aims as it starts and as it ends, in radians across and up: a shot that sweeps lands as a streak. </summary>
        public Vector2 AimFrom, AimTo;
    }

    /// <summary>
    /// After the gush, cum keeps welling out at the bottom of the opening for a while, fading: so many bits a second at first (with a full amount in), for
    /// so many seconds from the penis coming out, each held to the one before, so they run down as one stream.
    /// </summary>
    public const float OozeRate = 9f, OozeFor = 14f, OozeFades = 4f;

    /// <summary> How far a shot may aim off the penis's line (radians), and how far it sweeps while it lasts: so shots land in different places, as streaks. </summary>
    public const float AimSpread = 0.12f, AimSweep = 0.16f;

    private sealed class Fill
    {
        public SocketState Socket = null!;
        public PlugState? Plug;
        public int Body;
        public byte Owner;
        public float Amount, Stays, Radius, Out = -1f, Next, Seep, Ooze;
        public int Last = -1, LastGeneration, LastOoze = -1, LastOozeGeneration;
        public bool WasIn = true;
    }

    public FluidScene(int capacity)
    {
        this.capacity = Math.Clamp(capacity, FluidSim.LeastDrops, FluidSim.MostDrops);
        Sim = new FluidSim(this, this.capacity);
        Plugin.ClientState.TerritoryChanged += OnZone;
    }

    public void Dispose() => Plugin.ClientState.TerritoryChanged -= OnZone;

    private void OnZone(uint territory) => Clear(false);

    private volatile bool cleanAsked;

    /// <summary> The user asked for a clean (/entwine clean, the button): done at the next step, and said to the partner. </summary>
    public void RequestClean() => cleanAsked = true;

    /// <summary> Everything gone and nothing shown, the partner not told: for when the deformer has stopped after an error and steps no longer come. </summary>
    public void Stop()
    {
        Clear(false);
        Showing = false;
    }

    /// <summary> Everything gone: from the user (said to the partner, whose screen cleans too), a change of zone, or the switch going off. </summary>
    public void Clear(bool told = true)
    {
        Sim.Clear();
        spurts.Clear();
        fills.Clear();
        floors.Clear();
        if (told)
            cleans = (byte)((cleans + 1) & 7);
    }

    /// <summary>
    /// One frame, after the bones are posed: <paramref name="own"/> is the user's body, <paramref name="partner"/> the one intimate mode is on with (either may be
    /// null); <paramref name="state"/> is intimate mode's.
    /// </summary>
    public void Step(Configuration config, bool enabled, IntimateState state, Intimate.IntimateService service, Member? own, Member? partner, float dt)
    {
        var on = enabled && config.AdultContent && config.IntimateMode && config.CumEnabled && Fault == null;

        // A clean is done now or not at all: one asked for while cum is off would otherwise wait, and clear the partner's screen whenever it next came on.
        var cleanNow = cleanAsked;
        cleanAsked = false;
        Looks[Own] = FluidLook.Of(config.CumColour, true, config.CumAmount, config.CumThickness, config.CumStays, cleans);
        service.OwnLook = Looks[Own] with { Shown = on };
        if (!on)
        {
            if (Sim.Used > 0 || spurts.Count > 0 || fills.Count > 0)
                Clear(false);
            Showing = false;
            quiet = "off";
            cues.Reset();
            return;
        }

        if (config.CumMost != capacity)
        {
            capacity = config.CumMost;
            Sim = new FluidSim(this, capacity);
            spurts.Clear();
            fills.Clear();
        }

        // Another partner (or none): what the last one said of their cum is not theirs.
        if (!ReferenceEquals(partner, lastPartner))
        {
            if (lastPartner != null)
            {
                service.ForgetPartnerLook();
                partnerCleans = 255;
            }

            lastPartner = partner;
        }

        var theirs = service.PartnerLook;
        Looks[Theirs] = theirs.Known ? theirs : Looks[Own] with { Known = false };
        LookShown[Own] = true;
        LookShown[Theirs] = !theirs.Known || theirs.Shown;
        if (theirs.Known && theirs.Clean != partnerCleans)
        {
            if (partnerCleans != 255)
                Clear(false);
            partnerCleans = theirs.Clean;
        }

        if (cleanNow)
            Clear();

        SetBody(0, own, dt);
        SetBody(1, partner, dt);

        // The pulses of the climax: a shot from the tip that is out, or more in the opening it is in.
        var times = state.Times(service.Clock());
        Span<PulseCue> due = stackalloc PulseCue[8];
        var count = state.Active ? cues.Step(times, due) : 0;
        if (!state.Active)
            cues.Reset();

        var giver = state.Gives ? own : partner;
        var giverLook = state.Gives ? Own : Theirs;
        for (var k = 0; k < count && giver != null; k++)
        {
            if (!LookShown[giverLook])
                continue;
            Pulse(giver, giverLook, due[k].Pulse, Math.Clamp(due[k].Strength, 0.2f, 1f), config.CumLeaks);
        }

        var busy = Sim.Used > 0 || spurts.Count > 0 || fills.Count > 0;
        Showing = busy;
        if (!busy)
        {
            quiet = "nothing out";
            return;
        }

        quiet = null;

        // The skin: all of it while something flies (to find what it meets), and the body a flow comes out of; else only the points drops sit
        // on, as they are asked for.
        var flying = Sim.Flying > 0 || spurts.Count > 0;
        for (var b = 0; b < BodyCount; b++)
            wholeFor[b] = flying;
        foreach (var fill in fills)
        {
            if (fill.Body >= 0 && fill.Body < BodyCount)
                wholeFor[fill.Body] = true;
        }

        for (var b = 0; b < BodyCount; b++)
        {
            if (skins[b] is not { } skin || bodies[b]?.Editor is not { Ready: true } editor)
                continue;

            if (!skin.Begin(editor))
            {
                Sim.Drop(b);
                (skins[b], reattach[b]) = (null, false);
                continue;
            }

            if (wholeFor[b] || reattach[b])
                skin.PoseAll();
            if (reattach[b])
            {
                Sim.Reattach(b);
                reattach[b] = false;
            }
        }

        StepSpurts(dt);
        StepFills(dt);
        // Each body's cum runs and draws out by its own player's thickness, as on that player's own screen.
        var (mineThick, theirsThick) = (Looks[Own].ThicknessShare, Looks[Theirs].ThicknessShare);
        Sim.Step(dt, [1f - 0.6f * mineThick, 1f - 0.6f * theirsThick], [0.3f + 0.6f * mineThick, 0.3f + 0.6f * theirsThick]);
    }

    private string SkinWord(int b) => skins[b] is not { } skin ? "none" : skin.Rough ? $"rough {skin.Count}" : $"{skin.Count} points";

    /// <summary>
    /// A body at one of the two places: its skin taken anew when the body or its measured skin changed. The drops on another body fall; on the same body
    /// measured anew they are put on the new skin.
    /// </summary>
    private void SetBody(int b, Member? member, float dt)
    {
        FluidSkin? skin = null;
        if (member?.Editor is { Ready: true } editor)
        {
            skin = member.Surface?.WholeSkin;
            if (skin == null)
            {
                // Made once for this body (a body whose bones it cannot find is not tried again every frame).
                if (!rough.TryGetValue(member, out var made) || !ReferenceEquals(made.Editor, editor))
                    rough[member] = made = (FluidSkin.FromCapsules(editor), editor);

                skin = made.Skin;
            }
        }

        if (skin != null)
            skinless[b] = 0f;
        if (!ReferenceEquals(bodies[b], member))
        {
            Sim.Drop(b);
            reattach[b] = false;
        }
        else if (!ReferenceEquals(skins[b], skin) && skins[b] is { } old)
        {
            // The same body with its skin measured anew: the drops on it are moved onto the new one where they are, their runs too, instead of falling.
            // For a moment without a skin (its skeleton not ready yet), or with only the rough one made from its bones, it keeps the one it had; without
            // one for a couple of seconds, they fall after all. The same points measured again keep their places as they are.
            if (skin == null && (skinless[b] += dt) > 2f)
            {
                Sim.Drop(b);
                reattach[b] = false;
            }
            else if (skin == null || skin.Rough && !old.Rough)
            {
                skin = old;
            }
            else if (skin.Count != old.Count || !skin.RestAt.AsSpan().SequenceEqual(old.RestAt))
            {
                // Held where they are as the body stands this frame, as the new skin will be placed.
                if (member?.Editor is { Ready: true } ready)
                    old.Begin(ready);
                Sim.Hold(b);
                reattach[b] = true;
            }
        }

        (bodies[b], skins[b]) = (member, skin);
        if (rough.Count > 8)
            rough.Clear();
    }

    /// <summary> One pulse of the climax, for the body that gives: a shot out of the tip when it is out, more in the opening when it is in. </summary>
    private void Pulse(Member giver, byte owner, int pulse, float strength, bool leaks)
    {
        var look = Looks[owner];
        var amount = look.AmountShare;
        var thick = look.ThicknessShare;
        var link = LinkEngine.IntimateLinkOf(giver);
        var plug = PenisOf(giver, link);
        if (plug == null)
            return;

        if (link.In && link.Gives && link.Socket is { } socket && ReferenceEquals(socket.Enter.Plug, plug))
        {
            if (!leaks)
                return;

            var body = BodyIndex(socket.Owner);
            if (body < 0)
                return;

            var fill = fills.Find(f => ReferenceEquals(f.Socket, socket) && f.Owner == owner);
            if (fill == null)
            {
                fill = new Fill { Socket = socket, Plug = plug, Body = body, Owner = owner };
                fills.Add(fill);
            }

            (fill.Plug, fill.WasIn, fill.Out) = (plug, true, -1f);
            fill.Amount = MathF.Min(fill.Amount + strength * (0.25f + 0.5f * amount), 2f);
            fill.Stays = look.StaysSeconds;
            fill.Radius = 0.0022f + 0.0022f * thick;
            return;
        }

        var spurt = new Spurt
        {
            Plug = plug, Owner = owner, Stays = look.StaysSeconds, SkipBody = BodyIndex(giver),
            For = 0.10f + 0.20f * strength * (0.6f + 0.4f * amount),
            Speed = (1.3f + 2.4f * strength) * (0.8f + 0.45f * amount),
            Rate = 220f + 320f * amount,
            Radius = (0.0022f + 0.0028f * thick) * (0.85f + 0.3f * strength),
        };
        spurt.AimFrom = InDisc() * AimSpread;
        spurt.AimTo = spurt.AimFrom + Vector2.Normalize(InDisc() + new Vector2(0f, 1e-3f)) * AimSweep * (0.5f + 0.5f * (float)random.NextDouble());
        spurts.Add(spurt);
        if (pulse == Climax.Pulses)
        {
            // After the last pulse: a dribble from the tip for a moment.
            spurts.Add(new Spurt
            {
                Plug = plug, Owner = owner, Stays = look.StaysSeconds, SkipBody = BodyIndex(giver), T = -0.35f, For = 1.4f, Speed = 0.12f, Rate = 14f + 20f * amount,
                Radius = (0.0024f + 0.0026f * thick),
            });
        }
    }

    private void StepSpurts(float dt)
    {
        for (var s = spurts.Count - 1; s >= 0; s--)
        {
            var spurt = spurts[s];
            spurt.T += dt;
            if (spurt.T > spurt.For)
            {
                spurts.RemoveAt(s);
                continue;
            }

            if (spurt.T < 0f || !TipOf(spurt.Plug, out var tip, out var way))
                continue;

            tip = OnItsSkin(spurt.Plug, tip, way);
            way = Aimed(way, Vector2.Lerp(spurt.AimFrom, spurt.AimTo, Math.Clamp(spurt.T / spurt.For, 0f, 1f)));

            spurt.Carry += spurt.Rate * dt;
            var share = spurt.T / spurt.For;
            var speed = spurt.Speed * (1f - 0.3f * share);

            // The drops of a frame left the tip one after another through it: each is as far along already as it has been out, so a stream comes
            // out as one rope, not a clump a frame.
            var count = (int)spurt.Carry;
            spurt.Carry -= count;
            for (var k = 0; k < count; k++)
            {
                var jitter = RandomDirection() * speed * 0.02f;
                var outFor = dt * (count - k) / count;
                var at = tip + way * (spurt.Radius * 1.2f + speed * outFor) + RandomDirection() * spurt.Radius * 0.3f;
                var linkTo = Sim.Alive(spurt.Last, spurt.LastGeneration) && Sim.State[spurt.Last] == DropState.Air ? spurt.Last : -1;
                var radius = spurt.Radius * (0.8f + 0.4f * (float)random.NextDouble());
                spurt.Last = Sim.Emit(at, way * speed + jitter, radius, spurt.Owner, spurt.Stays, linkTo, spurt.SkipBody, 0.3f);
                spurt.LastGeneration = spurt.Last >= 0 ? Sim.Generation[spurt.Last] : 0;
            }
        }
    }

    /// <summary> What fills an opening: seeps out round the penis while it is in, gushes out as it comes out, then drips for a while. </summary>
    private void StepFills(float dt)
    {
        for (var f = fills.Count - 1; f >= 0; f--)
        {
            var fill = fills[f];
            var socket = fill.Socket;
            var skin = fill.Body >= 0 ? skins[fill.Body] : null;
            fill.Amount -= dt / 150f;
            if (fill.Amount <= 0.02f || skin == null || !socket.Found || !ReferenceEquals(bodies[fill.Body], socket.Owner))
            {
                fills.RemoveAt(f);
                continue;
            }

            var into = socket.HasIntoBody && socket.WorldIntoBody.LengthSquared() > 1e-6f ? Vector3.Normalize(socket.WorldIntoBody) : -Vector3.UnitY;
            var outward = -into;
            var opening = socket.WorldPos;
            var isIn = fill.Plug != null && ReferenceEquals(socket.Enter.Plug, fill.Plug) && !socket.Enter.Light && socket.Enter.Depth > 0.01f;
            if (isIn)
            {
                // Round the penis: a little at a time onto the skin by the opening, where it gathers and runs.
                fill.Out = -1f;
                fill.Seep += dt * fill.Amount * 5f;
                while (fill.Seep >= 1f)
                {
                    fill.Seep -= 1f;
                    var round = Across(outward, (float)random.NextDouble() * MathF.Tau) * (0.010f + 0.008f * (float)random.NextDouble());
                    var point = skin.Nearest(opening + round + outward * 0.004f, 0.03f);
                    if (point >= 0)
                        Sim.Place(fill.Body, point, fill.Radius * (0.9f + 0.4f * (float)random.NextDouble()), fill.Owner, fill.Stays);
                    fill.Amount -= 0.004f;
                }

                fill.WasIn = true;
                continue;
            }

            if (fill.WasIn)
            {
                fill.WasIn = false;
                fill.Out = 0f;
                fill.Last = -1;
            }

            fill.Out += dt;
            if (fill.Out < 2.5f)
            {
                // Coming out: a gush. Most of it wells out onto the skin round and under the opening, where it gathers and runs down; the rest
                // spills out of it on strings.
                var rate = 160f * fill.Amount * MathF.Exp(-fill.Out / 0.9f);
                fill.Seep += rate * dt;
                var down = Down(outward);
                while (fill.Seep >= 1f)
                {
                    fill.Seep -= 1f;
                    fill.Amount -= 0.004f;
                    var size = fill.Radius * (1f + 0.4f * (float)random.NextDouble());
                    if (random.NextDouble() < 0.55)
                    {
                        var round = Across(outward, (float)random.NextDouble() * MathF.Tau) * (0.006f + 0.008f * (float)random.NextDouble());
                        var point = skin.Nearest(opening + round + down * 0.008f + outward * 0.004f, 0.03f);
                        if (point >= 0)
                            Sim.Place(fill.Body, point, size, fill.Owner, fill.Stays);
                        continue;
                    }

                    var at = opening + outward * 0.006f + Across(outward, (float)random.NextDouble() * MathF.Tau) * 0.004f;
                    var velocity = outward * (0.05f + 0.15f * MathF.Min(fill.Amount, 1f)) * MathF.Exp(-fill.Out / 1.2f) + down * 0.05f + RandomDirection() * 0.015f;
                    var linkTo = Sim.Alive(fill.Last, fill.LastGeneration) && Sim.State[fill.Last] == DropState.Air ? fill.Last : -1;
                    fill.Last = Sim.Emit(at, velocity, size, fill.Owner, fill.Stays, linkTo, -1, 0f);
                    fill.LastGeneration = fill.Last >= 0 ? Sim.Generation[fill.Last] : 0;
                }

                continue;
            }

            // Then it keeps welling out at the bottom of the opening, fading, each bit held to the one before: a stream that runs down.
            if (fill.Out < OozeFor)
            {
                fill.Ooze += OozeRate * MathF.Min(fill.Amount, 1.5f) * MathF.Exp(-(fill.Out - 2.5f) / OozeFades) * dt;
                while (fill.Ooze >= 1f)
                {
                    fill.Ooze -= 1f;
                    var bottom = opening + outward * 0.003f + Down(outward) * 0.007f + Across(outward, (float)random.NextDouble() * MathF.Tau) * 0.003f;
                    var point = skin.Nearest(bottom, 0.03f);
                    if (point < 0)
                        break;

                    var linkTo = Sim.Alive(fill.LastOoze, fill.LastOozeGeneration) && Sim.State[fill.LastOoze] == DropState.Stuck ? fill.LastOoze : -1;
                    fill.LastOoze = Sim.Place(fill.Body, point, fill.Radius * (1f + 0.3f * (float)random.NextDouble()), fill.Owner, fill.Stays, linkTo);
                    fill.LastOozeGeneration = fill.LastOoze >= 0 ? Sim.Generation[fill.LastOoze] : 0;
                    fill.Amount -= 0.003f;
                }
            }

            // Afterwards: a bead at the bottom of the opening now and then, with a string that draws out under its weight and snaps.
            fill.Next -= dt;
            if (fill.Next > 0f)
                continue;

            fill.Next = 1.2f + 2.2f * (float)random.NextDouble() + 2f / MathF.Max(fill.Amount, 0.2f);
            var low = opening + outward * 0.003f + Down(outward) * 0.008f;
            var bead = skin.Nearest(low, 0.03f);
            if (bead < 0)
                continue;

            var held = Sim.Place(fill.Body, bead, fill.Radius * 1.3f, fill.Owner, fill.Stays);
            if (held < 0)
                continue;

            var last = held;
            for (var k = 0; k < 4; k++)
            {
                var at = Sim.At[held] + new Vector3(0f, -0.004f * (k + 1), 0f);
                last = Sim.Emit(at, new Vector3(0f, -0.03f, 0f), fill.Radius * (k == 3 ? 1.4f : 0.8f), fill.Owner, fill.Stays, last, fill.Body, 0.6f);
                if (last < 0)
                    break;
            }

            fill.Amount -= 0.03f;
        }
    }

    /// <summary> The penis of a body: the one that is in, else its first one switched on that is found. </summary>
    private static PlugState? PenisOf(Member body, in IntimateLink link)
    {
        if (link.In && link.Gives && link.Socket?.Enter.Plug is { } inside && ReferenceEquals(inside.Owner, body))
            return inside;

        foreach (var plug in body.Plugs)
        {
            if (plug.Found && plug.Setup.Enabled && plug.Setup.Template == PartTemplates.Plug && plug.Count >= 2)
                return plug;
        }

        return null;
    }

    /// <summary> Where the tip of a penis is this frame and which way it points, in the world. </summary>
    private static bool TipOf(PlugState plug, out Vector3 tip, out Vector3 way)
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

    private int BodyIndex(Member body) => ReferenceEquals(bodies[0], body) ? 0 : ReferenceEquals(bodies[1], body) ? 1 : -1;

    /// <summary> How close to the front of the penis's skin points count as its end, in metres. </summary>
    public const float TipCap = 0.003f;

    /// <summary> What was last said in the log about where the stream starts, to say it again only when it changes much. </summary>
    private float tipSaid = float.NaN;
    private string tipFrom = string.Empty;

    /// <summary>
    /// Where the penis really ends: of the giver's skin carried by the penis's last two bones, the front of it (the points within <see cref="TipCap"/> of the
    /// furthest along it), their middle; else as far past its bones as its measured skin goes; else where its bones put the tip. The bones' tip is a set
    /// length past the last bone, which for most penis models lies inside the head.
    /// </summary>
    private Vector3 OnItsSkin(PlugState plug, Vector3 tip, Vector3 way)
    {
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        var piece = plug.Solved && n >= 1 ? Vector3.Distance(plug.ChainWorld[n], plug.ChainWorld[n - 1]) : 0.025f;
        var end = tip;
        var from = "its bones' tip (no skin found on its last bones)";
        var b = BodyIndex(plug.Owner);
        if (b >= 0 && skins[b] is { Posed: true, Rough: false } skin && plug.Count >= 2 && plug.Names.Length >= plug.Count)
        {
            int last = -1, before = -1;
            for (var i = 0; i < skin.Bones.Length; i++)
            {
                if (skin.Bones[i] == plug.Names[plug.Count - 1])
                    last = i;
                else if (skin.Bones[i] == plug.Names[plug.Count - 2])
                    before = i;
            }

            var now = skin.Now;
            var furthest = float.NegativeInfinity;
            if (last >= 0 || before >= 0)
            {
                for (var v = 0; v < now.Length; v++)
                {
                    var bone = skin.MainBone(v);
                    if ((bone == last || bone == before) && float.IsFinite(now[v].X))
                        furthest = MathF.Max(furthest, Vector3.Dot(now[v] - tip, way));
                }
            }

            if (float.IsFinite(furthest))
            {
                var sum = Vector3.Zero;
                var count = 0;
                for (var v = 0; v < now.Length; v++)
                {
                    var bone = skin.MainBone(v);
                    if ((bone == last || bone == before) && float.IsFinite(now[v].X) && Vector3.Dot(now[v] - tip, way) >= furthest - TipCap)
                        (sum, count) = (sum + now[v], count + 1);
                }

                (end, from) = (sum / count, "the front of the penis's own skin");
            }
            else if (LinkEngine.SkinPastChain(plug) is > 0f and var more)
            {
                (end, from) = (tip + way * more, "the penis's measured length past its bones");
            }
        }

        // Nothing further than a piece short of the bones' tip, or two and a half past it: anything else is not this penis.
        var moved = Vector3.Dot(end - tip, way);
        if (moved < -piece || moved > 2.5f * piece)
            (end, from, moved) = (tip, "its bones' tip (the skin found was too far off)", 0f);

        if (float.IsNaN(tipSaid) || MathF.Abs(moved - tipSaid) > 0.01f || from != tipFrom)
        {
            (tipSaid, tipFrom) = (moved, from);
            var off = end - tip - way * moved;
            FileLog.Write($"cum: the shot starts at {from}, {MathF.Abs(moved) * 100f:F1} cm {(moved < 0f ? "short of" : "past")} where its bones put the tip, {off.Length() * 100f:F1} cm off their line");
        }

        return end;
    }

    private Vector3 RandomDirection()
    {
        var z = 2f * (float)random.NextDouble() - 1f;
        var a = MathF.Tau * (float)random.NextDouble();
        var r = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
        return new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z);
    }

    /// <summary> A point in a circle of radius 1, any point as likely as any other. </summary>
    private Vector2 InDisc()
    {
        var a = MathF.Tau * (float)random.NextDouble();
        var r = MathF.Sqrt((float)random.NextDouble());
        return new Vector2(r * MathF.Cos(a), r * MathF.Sin(a));
    }

    /// <summary> A direction turned off its own line by small angles across and up. </summary>
    private static Vector3 Aimed(Vector3 way, Vector2 off)
    {
        if (off.LengthSquared() < 1e-10f)
            return way;

        var one = Across(way, 0f);
        var two = Vector3.Cross(way, one);
        return Vector3.Normalize(way + one * MathF.Tan(off.X) + two * MathF.Tan(off.Y));
    }

    /// <summary> A direction at right angles to <paramref name="axis"/>, turned by an angle round it. </summary>
    private static Vector3 Across(Vector3 axis, float angle)
    {
        var one = Vector3.Normalize(MathF.Abs(axis.Y) < 0.9f ? Vector3.Cross(axis, Vector3.UnitY) : Vector3.Cross(axis, Vector3.UnitX));
        var two = Vector3.Cross(axis, one);
        return one * MathF.Cos(angle) + two * MathF.Sin(angle);
    }

    /// <summary> Down along the plane at right angles to <paramref name="axis"/>: where the bottom of an opening facing that way is. </summary>
    private static Vector3 Down(Vector3 axis)
    {
        var down = -Vector3.UnitY - axis * Vector3.Dot(-Vector3.UnitY, axis);
        return down.LengthSquared() > 1e-6f ? Vector3.Normalize(down) : Across(axis, 0f);
    }

    // ---- What the drops ask of the scene ----

    public bool Hit(Vector3 from, Vector3 to, float radius, int skipBody, out SkinHit hit)
    {
        hit = default;
        var best = float.MaxValue;
        for (var b = 0; b < BodyCount; b++)
        {
            if (b == skipBody || skins[b] is not { Posed: true } skin)
                continue;

            var point = skin.Hit(from, to, radius, out var along);
            if (point < 0 || along >= best)
                continue;

            best = along;
            hit = new SkinHit(b, point, skin.Now[point], skin.NowNormal[point]);
        }

        return best < float.MaxValue;
    }

    public bool SkinAt(int body, int point, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (default, Vector3.UnitY);
        return body >= 0 && body < BodyCount && skins[body] is { } skin && skin.PointAt(point, out at, out normal);
    }

    public int Nearest(int body, Vector3 at, float within)
        => body >= 0 && body < BodyCount && skins[body] is { Posed: true } skin ? skin.Nearest(at, within) : -1;

    public int Nearest(int body, Vector3 at, float within, Vector3 facing)
        => body >= 0 && body < BodyCount && skins[body] is { Posed: true } skin ? skin.Nearest(at, within, facing) : -1;

    public int Toward(int body, int point, Vector3 target)
        => body >= 0 && body < BodyCount && skins[body] is { } skin ? skin.Toward(point, target) : point;

    public float FloorUnder(Vector3 at)
    {
        var key = ((int)MathF.Floor(at.X / 0.1f), (int)MathF.Floor(at.Z / 0.1f), (int)MathF.Floor(at.Y / 1f));
        if (floors.TryGetValue(key, out var known))
            return known;

        if (floors.Count > 8192)
            floors.Clear();

        var found = float.NaN;
        try
        {
            var origin = new Vector3(at.X, at.Y + 0.3f, at.Z);
            if (BGCollisionModule.RaycastMaterialFilter(origin, new Vector3(0f, -1f, 0f), out var hitInfo, 4f) && float.IsFinite(hitInfo.Point.Y))
                found = hitInfo.Point.Y;
        }
        catch (Exception)
        {
            found = float.NaN;
        }

        floors[key] = found;
        return found;
    }
}
