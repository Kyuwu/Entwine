namespace Entwine.Fluid;

/// <summary>
/// The liquid drawer's shaders, compiled when it first draws. Cum in the air is traced as balls and rods, each pixel keeping the nearest; its depth and
/// thickness are smoothed together, so drops near each other run into one surface. Cum that has landed is a film on the surface the game drew there: each
/// drop adds a soft hill of height round its place on that surface, the hills run together like wet glue, and the film is lit from its own slopes. A film
/// is see-through where it is thin and milky where it is thick, wet all over, a little darker where it gathers in a crease.
/// </summary>
internal static class FluidShaders
{
    public const string Source = """
cbuffer Frame : register(b0)
{
    row_major float4x4 ViewProj;
    row_major float4x4 InvViewProj;
    float4 Eye;        // xyz: the camera in the world
    float4 Screen;     // width, height, 1/width, 1/height
    float4 DepthMap;   // the depth texture's scale against the screen (x, y), its values flipped (z), the scene's depth is used (w)
    float4 Flags;      // the matrix gives reversed depth (x), the background's depth after flipping (y)
    float4 Shade;      // how quickly it turns milky (per metre), refraction, gloss, shine
    float4 Light;      // xyz: toward the light; w: ambient
    float4 Blur;       // direction (x, y), the smoothing's reach in pixels (z), how sharply a depth step stops the smoothing (w)
    float4 Right;      // the camera's right, in the world
    float4 Up;         // the camera's up, in the world
    float4 Cover;      // cum in the air: the smoothed thickness from which it starts to show (x) and is whole (y), in metres; how far to look for its colour, in pixels (z); how far the film is smoothed, in pixels (w)
    float4 Film;       // landed cum: how quickly it turns milky (per metre, x); the height from which it is wet all over (y); how far from the seen surface a drop's film may lie (z); how dark it is where it gathers (w)
    float4 Sheet;      // landed cum: the height of the drops' hills together below which there is no film (x), so it has an edge like glue; how much its slopes turn the light (y); how much of the light round about it takes in where it faces away (z)
    float4 Bead;       // landed cum: the height over which its edge stands up like a bead (x) and how steep it stands at the very edge (y, a height); how much it mirrors, head on (z); how bright its glints are (w)
    float4 Snap;       // landed cum: how far a drop may be from the surface the game drew at its middle and still be moved onto it (x); how far from that surface its film may then lie (y)
    float4 Glue;       // glue models: how many pieces (x), tiles across the picture (y), the strength at which the glue's surface stands (z), how quickly it turns milky per metre (w)
};

// The cameras the scene's depth may have been drawn with this frame: the game's own, read as the frame is shown and a frame before. Which fits the depth
// best is found on the graphics card (FitPS), and every pass after it uses that one: the game draws the scene on one thread and moves the camera on another,
// so what is read on the CPU can be a frame ahead of the depth.
// Now and then the game's depth holds nothing of the scene for a frame; then the depth and camera kept from the last frame that fitted stand in (camera 4),
// for a few frames at most, so the cum does not blink out.
struct Cam { row_major float4x4 VP; row_major float4x4 IVP; float4 E; };
StructuredBuffer<Cam> Cams : register(t5);
Texture2D<float4> Chosen : register(t6);    // x: the camera chosen (4: the kept one); y: how far off it was; z: at how many points it fitted; w: points tried
Texture2D<float> GameDepth : register(t7);
Texture2D<float> KeptDepth : register(t8);  // the last fitting frame's depth, at the picture's size, already turned the camera's way
Texture2D<float4> KeptCam : register(t9);   // its camera: rows 0 to 3 the view-projection, 4 to 7 its inverse, 8 the eye and the frame it was kept
cbuffer Probes : register(b1)
{
    float4 Probe[32];  // xyz: points on skin and floor where drops lie
    float4 Probing;    // how many points (x) and cameras (y); this frame's number (z); how many frames a kept depth may stand in (w)
};

static float4x4 VPc;
static float4x4 IVPc;
static float3 EYEc;
static bool Kept;

Cam KeptCamera()
{
    Cam c;
    c.VP = float4x4(KeptCam.Load(int3(0, 0, 0)), KeptCam.Load(int3(1, 0, 0)), KeptCam.Load(int3(2, 0, 0)), KeptCam.Load(int3(3, 0, 0)));
    c.IVP = float4x4(KeptCam.Load(int3(4, 0, 0)), KeptCam.Load(int3(5, 0, 0)), KeptCam.Load(int3(6, 0, 0)), KeptCam.Load(int3(7, 0, 0)));
    c.E = KeptCam.Load(int3(8, 0, 0));
    return c;
}

void UseCamera()
{
    uint k = (uint)Chosen.Load(int3(0, 0, 0)).x;
    Kept = k == 4;
    Cam c;
    if (Kept)
        c = KeptCamera();
    else
        c = Cams[min(k, 3)];
    VPc = c.VP;
    IVPc = c.IVP;
    EYEc = c.E.xyz;
}

// The game's depth at a pixel of the picture, turned the camera's way.
float GameDepthAt(float2 pixel)
{
    float d = GameDepth.Load(int3(int2(pixel * DepthMap.xy), 0));
    return DepthMap.z > 0.5 ? 1 - d : d;
}

// The scene's depth at a pixel: this frame's, or the kept one standing in.
float DepthAt(float2 pixel)
{
    return Kept ? KeptDepth.Load(int3(int2(pixel), 0)) : GameDepthAt(pixel);
}

// A piece: A and B its ends (w: radius, or for a film its half width), N the way it faces (w: how flat, for a ball drawn without the scene's depth),
// C its colour (w: how far behind the scene it may be and still show), D what it is (x: 0 a ball, 1 a rod, 2 a patch of film, 3 a strip of film;
// y and z: for a film, its height at A and at B; w: glue models, for a piece in the air that hangs on a landed drop, 1 + that drop's piece, whose move
// onto the surface drawn it takes too).
struct Piece { float4 A; float4 B; float4 N; float4 C; float4 D; };
StructuredBuffer<Piece> Pieces : register(t0);

float3 RayDir(float2 pixel)
{
    float2 ndc = float2(pixel.x * Screen.z * 2 - 1, 1 - pixel.y * Screen.w * 2);
    float4 w = mul(float4(ndc, 0.5, 1), IVPc);
    return normalize(w.xyz / w.w - EYEc);
}

// How far along a ray from the camera the scene is at a pixel; 1e9 for the background.
float SceneT(float2 pixel, float3 rd)
{
    float d = DepthAt(pixel);
    if (abs(d - Flags.y) < 1e-7) return 1e9;
    float2 ndc = float2(pixel.x * Screen.z * 2 - 1, 1 - pixel.y * Screen.w * 2);
    float4 w = mul(float4(ndc, d, 1), IVPc);
    if (abs(w.w) < 1e-12) return 1e9;
    float3 p = w.xyz / w.w;
    return dot(p - EYEc, rd);
}

float2 Ellipsoid(float3 ro, float3 rd, float3 c, float r, float3 n, float f)
{
    float3 o = ro - c;
    float k = 1.0 / max(f, 0.02) - 1.0;
    float3 o2 = o + n * dot(o, n) * k;
    float3 d2 = rd + n * dot(rd, n) * k;
    float a = dot(d2, d2);
    float b = dot(o2, d2);
    float cc = dot(o2, o2) - r * r;
    float h = b * b - a * cc;
    if (h < 0) return float2(-1, -1);
    h = sqrt(h);
    return float2((-b - h) / a, (-b + h) / a);
}

// A rod from pa to pb, flattened to f of its thickness along n (f 1: round). The space is squashed along n so the flat rod is a round one; the ray keeps
// its parameter, so the distance found is the real one.
float Capsule(float3 ro, float3 rd, float3 pa, float3 pb, float r, float3 n, float f)
{
    float k = 1.0 / max(f, 0.02) - 1.0;
    float3 oa = ro - pa;
    float3 ba = pb - pa;
    oa += n * dot(oa, n) * k;
    ba += n * dot(ba, n) * k;
    rd += n * dot(rd, n) * k;
    float baba = dot(ba, ba);
    float bard = dot(ba, rd);
    float baoa = dot(ba, oa);
    float rdoa = dot(rd, oa);
    float oaoa = dot(oa, oa);
    float rdrd = dot(rd, rd);
    float a = baba * rdrd - bard * bard;
    float b = baba * rdoa - baoa * bard;
    float c = baba * oaoa - baoa * baoa - r * r * baba;
    float h = b * b - a * c;
    if (h >= 0.0 && abs(a) > 1e-12)
    {
        float t = (-b - sqrt(h)) / a;
        float y = baoa + t * bard;
        if (y > 0.0 && y < baba) return t;
        float3 oc = (y <= 0.0) ? oa : oa - ba;
        b = dot(rd, oc);
        c = dot(oc, oc) - r * r;
        h = b * b - rdrd * c;
        if (h > 0.0) return (-b - sqrt(h)) / rdrd;
    }
    else if (baba < 1e-12)
    {
        h = rdoa * rdoa - rdrd * (oaoa - r * r);
        if (h > 0.0) return (-rdoa - sqrt(h)) / rdrd;
    }
    return -1.0;
}

// shift: how far a landed piece is moved, along the view, onto the surface the game drew where its middle is seen (w 1 where it was), since the skin a drop
// rides on is the plugin's own estimate of the body and can lie a few centimetres off the one drawn (tights, shapes, physics).
struct V2P { float4 pos : SV_Position; nointerpolation uint id : PIECE; nointerpolation float4 shift : SHIFT; };

float3 Facing(Piece p)
{
    return dot(p.N.xyz, p.N.xyz) > 1e-12 ? normalize(p.N.xyz) : float3(0, 1, 0);
}

// Moved only onto a surface it can be lying on: toward the camera where the piece faces the camera at all (on the far side of a limb, the near side of
// it is not its skin), back from the camera only where it faces the camera. Seen edge on, what shows behind it is past the edge of its skin (a tail
// swinging by, the floor), so there by a centimetre at most.
float4 SnapOf(float3 at, float3 n)
{
    float4 clip = mul(float4(at, 1), VPc);
    if (clip.w <= 1e-5) return 0;
    float2 ndc = clip.xy / clip.w;
    if (abs(ndc.x) > 1 || abs(ndc.y) > 1) return 0;
    float2 pixel = float2((ndc.x + 1) * 0.5 * Screen.x, (1 - ndc.y) * 0.5 * Screen.y);
    float3 rd = normalize(at - EYEc);
    float t = SceneT(pixel, rd);
    if (t > 1e8) return 0;
    float off = t - length(at - EYEc);
    float facing = dot(-rd, n);
    float most = off < 0 ? (facing > -0.15 ? Snap.x : 0) : lerp(0.01, Snap.x, saturate((facing - 0.2) / 0.25));
    return abs(off) <= most ? float4(rd * off, 1) : 0;
}

V2P SplatVS(uint v : SV_VertexID, uint i : SV_InstanceID)
{
    UseCamera();
    Piece p = Pieces[i];
    float4 shift = p.D.x > 1.5 && DepthMap.w > 0.5 ? SnapOf((p.A.xyz + p.B.xyz) * 0.5, Facing(p)) : 0;
    p.A.xyz += shift.xyz;
    p.B.xyz += shift.xyz;
    float3 mid = (p.A.xyz + p.B.xyz) * 0.5;
    float size = length(p.B.xyz - p.A.xyz) * 0.5 + max(p.A.w, p.B.w);
    float3 toEye = EYEc - mid;
    float far = length(toEye);
    toEye = far > 1e-5 ? toEye / far : float3(0, 0, 1);
    float3 side = normalize(cross(abs(toEye.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0), toEye));
    float3 up = cross(toEye, side);
    float2 c = float2((v & 1) ? 1 : -1, (v & 2) ? 1 : -1);
    float pull = min(size, far * 0.5);
    float grow = far > pull ? far / (far - pull) : 1;
    float3 w = mid + toEye * pull + (side * c.x + up * c.y) * size * 1.1 / grow;
    V2P o;
    o.pos = mul(float4(w, 1), VPc);
    o.id = i;
    o.shift = shift;
    return o;
}

struct SplatOut { float dist : SV_Target0; float4 colour : SV_Target1; float4 film : SV_Target2; };

// The height a film piece adds where the ray meets the scene, or -1 where it adds none. A dome: round on top, steep at its edge, as a drop of glue
// stands; domes next to each other run together into one, with a soft crease between.
// The way a piece faces, as a unit; up where it has none (so no piece can bring a number that is not one into the film, which the smoothing would spread
// into a black block).
float FilmHeight(Piece p, float3 s, float reach)
{
    float3 n = Facing(p);
    float3 local = s - p.A.xyz;
    float along = dot(local, n);
    if (abs(along) > reach) return -1;
    float3 flat = local - n * along;
    float r, top;
    if (p.D.x < 2.5)
    {
        r = p.A.w;
        top = p.D.y;
    }
    else
    {
        float3 ab = p.B.xyz - p.A.xyz;
        ab -= n * dot(ab, n);
        float u = saturate(dot(flat, ab) / max(dot(ab, ab), 1e-12));
        flat -= ab * u;
        r = lerp(p.A.w, p.B.w, u);
        top = lerp(p.D.y, p.D.z, u);
    }
    float x2 = dot(flat, flat) / max(r * r, 1e-12);
    if (x2 >= 1) return -1;
    // Round on top and easing into its edge, so domes that overlap run together without a ring. A drop knows only roughly where the skin is: further
    // from the surface seen there, it counts for less.
    float k = 1 - x2;
    return top * k * sqrt(k) * (1 - smoothstep(reach * 0.6, reach, abs(along)));
}

SplatOut SplatPS(V2P i)
{
    UseCamera();
    Piece p = Pieces[i.id];
    float3 rd = RayDir(i.pos.xy);
    float3 ro = EYEc;
    SplatOut o;
    o.dist = 1e9;
    o.colour = 0;
    o.film = 0;

    bool film = p.D.x > 1.5;
    if (film && DepthMap.w > 0.5)
    {
        float scene = SceneT(i.pos.xy, rd);
        if (scene > 1e8) discard;
        // Moved onto the surface the game drew, it lies close to it; where that surface was not found at its middle, it may lie further off.
        p.A.xyz += i.shift.xyz;
        p.B.xyz += i.shift.xyz;
        float h = FilmHeight(p, ro + rd * scene, i.shift.w > 0.5 ? Snap.y : Film.z);
        if (!(h > 0) || h > 1) discard;
        o.colour = float4(p.C.rgb * h, h);
        o.film = float4(Facing(p) * h, h);
        return o;
    }

    // In the air (or a film where the scene's depth is not to be had: then a flat ball or a flat rod of the same size).
    float t0, t1;
    if (p.D.x < 0.5 || p.D.x > 1.5 && p.D.x < 2.5)
    {
        float f = p.D.x < 0.5 ? 1.0 : clamp(p.D.y / max(p.A.w, 1e-6), 0.02, 1.0);
        float2 t = Ellipsoid(ro, rd, p.A.xyz, p.A.w, Facing(p), f);
        if (t.x <= 0) discard;
        t0 = t.x;
        t1 = t.y;
    }
    else
    {
        float r = 0.5 * (p.A.w + p.B.w);
        float f = p.D.x < 1.5 ? 1.0 : clamp(0.5 * (p.D.y + p.D.z) / max(r, 1e-6), 0.02, 1.0);
        float t = Capsule(ro, rd, p.A.xyz, p.B.xyz, r, f < 1.0 ? Facing(p) : float3(0, 1, 0), f);
        if (t <= 0) discard;
        t0 = t;
        t1 = t + r * 1.6 * f;
    }
    // How far behind what the scene shows this piece may be and still be seen.
    float allowance = p.C.w > 0 ? p.C.w : 0.002;
    if (DepthMap.w > 0.5)
    {
        float scene = SceneT(i.pos.xy, rd);
        if (t0 > scene + allowance) discard;
        t1 = min(t1, scene + allowance);
    }
    float chord = max(t1 - t0, 0.0003);
    o.dist = t0;
    o.colour = float4(p.C.rgb * chord, chord);
    return o;
}

float4 FullVS(uint v : SV_VertexID) : SV_Position
{
    float2 uv = float2((v << 1) & 2, v & 2);
    return float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
}

// How one camera fits a depth at the points where drops lie: x at how many points the depth is near them (within 4 cm: the plugin's own estimate of the
// skin lies a few centimetres off the body drawn, but a depth that shows something else is much further off), y how far off it is in all (each point at
// most 10 cm, so a point hidden behind something or off the screen counts as far off for every camera alike).
float2 FitOf(Cam c, int probes, bool kept)
{
    float hits = 0, sum = 0;
    for (int k = 0; k < probes; k++)
    {
        float3 p = Probe[k].xyz;
        float4 clip = mul(float4(p, 1), c.VP);
        float miss = 0.1;
        if (clip.w <= 1e-5) { sum += miss; continue; }
        float2 ndc = clip.xy / clip.w;
        if (abs(ndc.x) > 0.98 || abs(ndc.y) > 0.98) { sum += miss; continue; }
        float2 pixel = float2((ndc.x + 1) * 0.5 * Screen.x, (1 - ndc.y) * 0.5 * Screen.y);
        float d = kept ? KeptDepth.Load(int3(int2(pixel), 0)) : GameDepthAt(pixel);
        if (abs(d - Flags.y) < 1e-7) { sum += miss; continue; }
        float4 w = mul(float4(ndc, d, 1), c.IVP);
        if (abs(w.w) < 1e-12) { sum += miss; continue; }
        float3 seen = w.xyz / w.w;
        float3 dir = normalize(p - c.E.xyz);
        float off = min(abs(dot(seen - c.E.xyz, dir) - length(p - c.E.xyz)), miss);
        sum += off;
        hits += off < 0.04 ? 1 : 0;
    }
    return float2(hits, sum);
}

// Which camera fits the scene's depth: the first, unless another fits at two more points where drops lie, or at as many or one more and is nearer in
// all (the first a little favoured, so near ties keep it). Where this frame's depth shows the body at far fewer points than the depth kept from a few frames before, that one
// stands in. Out: the one chosen, how far off it was on average (metres), at how many points it fitted, how many points were tried.
float4 FitPS(float4 pos : SV_Position) : SV_Target
{
    int probes = (int)Probing.x;
    int count = max((int)Probing.y, 1);
    if (probes < 3) return float4(0, -1, 0, probes);
    float bestHits = -1, bestSum = 1e9;
    int chosen = 0;
    for (int m = 0; m < count; m++)
    {
        float2 fit = FitOf(Cams[m], probes, false);
        float sum = fit.y + (m > 0 ? 0.0015 * probes : 0);
        // Near at two more points, another reading wins; one more point may be chance (a camera turned a little finds the same body at about the same
        // distance), so then it has to be nearer in all as well.
        if (m == 0 || fit.x >= bestHits + 2 || (fit.x >= bestHits && sum < bestSum)) { bestHits = fit.x; bestSum = sum; chosen = m; }
    }
    // The depth kept from a few frames before stands in where this frame's shows the body at far fewer points than it did (this frame's holds something
    // else, or nothing).
    float4 kept = KeptCam.Load(int3(8, 0, 0));
    if (kept.w > 0 && Probing.z - kept.w <= Probing.w)
    {
        float2 fit = FitOf(KeptCamera(), probes, true);
        if (fit.x >= 2 && bestHits * 3 < fit.x) { bestHits = fit.x; bestSum = fit.y; chosen = 4; }
    }
    return float4(chosen, (bestSum - (chosen > 0 && chosen < 4 ? 0.0015 * probes : 0)) / probes, max(bestHits, 0), probes);
}

// The depth and camera of a frame that fitted, kept for frames that do not: written only when this frame's chosen camera fitted at some point.
bool KeepThis()
{
    float4 fit = Chosen.Load(int3(0, 0, 0));
    return fit.x < 3.5 && fit.z >= 2;
}

float KeepDepthPS(float4 pos : SV_Position) : SV_Target
{
    if (!KeepThis()) discard;
    return GameDepthAt(pos.xy);
}

float4 KeepCamPS(float4 pos : SV_Position) : SV_Target
{
    if (!KeepThis()) discard;
    Cam c = Cams[min((uint)Chosen.Load(int3(0, 0, 0)).x, 3)];
    int row = (int)pos.x;
    return row < 4 ? c.VP[row] : row < 8 ? c.IVP[row - 4] : float4(c.E.xyz, Probing.z);
}

// The nearest distance and how much liquid the view goes through, side by side, for the smoothing. Only cum in the air: a film has no thickness here.
Texture2D<float> Dist : register(t0);
Texture2D<float4> Gathered : register(t1);
Texture2D<float4> FilmIn : register(t2);

float2 PackPS(float4 pos : SV_Position) : SV_Target
{
    int2 at = int2(pos.xy);
    return float2(Dist.Load(int3(at, 0)), max(Gathered.Load(int3(at, 0)).a - FilmIn.Load(int3(at, 0)).a, 0));
}

// One direction of the smoothing. Depth: averaged with neighbours at about the same depth where the pixel has liquid, and taken from its neighbours where
// it has none (which fills the gaps between drops). Thickness: plainly blurred, so it reaches into the gaps and rounds the edges.
Texture2D<float2> Field : register(t0);

float2 BlurPS(float4 pos : SV_Position) : SV_Target
{
    int2 at = int2(pos.xy);
    float2 c = Field.Load(int3(at, 0));
    bool has = c.x < 1e5;
    float depthSum = has ? c.x : 0;
    float depthWeight = has ? 1 : 0;
    float thickSum = c.y;
    float thickWeight = 1;
    float radius = Blur.z;
    [unroll] for (int k = 1; k <= 8; k++)
    {
        float2 step = Blur.xy * (k * radius / 8.0);
        float2 s1 = Field.Load(int3(at + int2(round(step)), 0));
        float2 s2 = Field.Load(int3(at - int2(round(step)), 0));
        float g = exp(-k * k / 18.0);
        thickSum += (s1.y + s2.y) * g;
        thickWeight += 2 * g;
        float d1 = (s1.x - c.x) * Blur.w;
        float d2 = (s2.x - c.x) * Blur.w;
        float w1 = s1.x < 1e5 ? g * (has ? exp(-d1 * d1) : 1) : 0;
        float w2 = s2.x < 1e5 ? g * (has ? exp(-d2 * d2) : 1) : 0;
        depthSum += s1.x * w1 + s2.x * w2;
        depthWeight += w1 + w2;
    }
    return float2(depthWeight > 1e-6 ? depthSum / depthWeight : 1e9, thickSum / thickWeight);
}

// One direction of the film's smoothing: its heights run together with their neighbours on the same surface, not across the edge of a thigh onto what is
// behind it (told apart by the scene's depth).
Texture2D<float4> FilmSrc : register(t0);

// The scene's depth at a pixel as a number that goes as one over the distance, whichever way the game keeps it; 0 for the background.
float Nearness(int2 at)
{
    float d = DepthAt(float2(at) + 0.5);
    return Flags.x > 0.5 ? d : 1 - d;
}

float4 FilmBlurPS(float4 pos : SV_Position) : SV_Target
{
    UseCamera();
    int2 at = int2(pos.xy);
    float c = Nearness(at);
    float4 sum = FilmSrc.Load(int3(at, 0));
    float weight = 1;
    float radius = Cover.w;
    [unroll] for (int k = 1; k <= 8; k++)
    {
        float2 step = Blur.xy * (k * radius / 8.0);
        int2 a = at + int2(round(step));
        int2 b = at - int2(round(step));
        float g = exp(-k * k / 18.0);
        float ra = (Nearness(a) - c) / max(c, 1e-7) * 40;
        float rb = (Nearness(b) - c) / max(c, 1e-7) * 40;
        float wa = g * exp(-ra * ra);
        float wb = g * exp(-rb * rb);
        sum += FilmSrc.Load(int3(a, 0)) * wa + FilmSrc.Load(int3(b, 0)) * wb;
        weight += wa + wb;
    }
    return sum / weight;
}

Texture2D<float2> Smooth : register(t0);
Texture2D<float4> Colours : register(t1);
Texture2D<float4> Scene : register(t2);
Texture2D<float4> FilmMap : register(t3);
SamplerState Linear : register(s0);

float3 PosAt(int2 at, float t)
{
    return EYEc + RayDir(float2(at) + 0.5) * t;
}

// The air's surface at a pixel: its smoothed depth.
float SurfaceAt(int2 at)
{
    float2 s = Smooth.Load(int3(at, 0));
    return s.x < 1e5 ? s.x : 1e9;
}

// Where the scene is at a pixel, in the world; w 0 for the background.
float4 SeenAt(int2 at)
{
    float2 pixel = float2(at) + 0.5;
    float3 rd = RayDir(pixel);
    float t = SceneT(pixel, rd);
    return t < 1e8 ? float4(EYEc + rd * t, 1) : float4(0, 0, 0, 0);
}

float Luminance(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

// The light round a pixel, from the picture itself: the skin under and round the cum shows the scene's light and shadow, and its colour. xyz: the light's
// colour (as skin of the usual colour would show that light: a red room makes cum pinkish red, a white one leaves it as it is; where the picture is too
// dark to tell, white); w: how bright it is.
float4 LightOf(float2 uv)
{
    float3 around = (Scene.Sample(Linear, uv + float2(0.02, 0)).rgb + Scene.Sample(Linear, uv - float2(0.02, 0)).rgb
                   + Scene.Sample(Linear, uv + float2(0, 0.02)).rgb + Scene.Sample(Linear, uv - float2(0, 0.02)).rgb) * 0.25;
    float lum = Luminance(around);
    float3 tint = clamp(around / max(lum, 1e-3) / float3(1.2, 0.95, 0.85), 0.25, 2.5);
    tint /= max(Luminance(tint), 1e-3);
    return float4(lerp(float3(1, 1, 1), tint, 0.85 * saturate(lum * 6)), clamp(lum / 0.55, 0.25, 1.3));
}

// The light round glue, as LightOf, from only where the scene is about as far as the glue (the skin it lies on), not where it shows the room metres
// behind an edge; near: how much of what was looked at is so. Never quite dark: glue is milky.
float4 GlueLight(float2 pixel, float tHit, out float near)
{
    near = 1;
    if (DepthMap.w < 0.5) return LightOf(pixel * Screen.zw);
    float3 sum = 0;
    float weight = 0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float a = k * 0.7853982;
        float2 q = clamp(pixel + float2(cos(a), sin(a)) * 0.02 * Screen.xy, 0, Screen.xy - 1);
        float t = SceneT(q, RayDir(q));
        float w = saturate((0.04 - abs(t - tHit)) / 0.025);
        sum += Scene.Load(int3(q, 0)).rgb * w;
        weight += w;
    }
    near = weight / 8;
    if (weight < 1e-3) return float4(1, 1, 1, 0.85);
    float3 around = sum / weight;
    float lum = Luminance(around);
    float3 tint = clamp(around / max(lum, 1e-3) / float3(1.2, 0.95, 0.85), 0.25, 2.5);
    tint /= max(Luminance(tint), 1e-3);
    return float4(lerp(float3(1, 1, 1), tint, 0.85 * saturate(lum * 6)), clamp(lum / 0.55, 0.4, 1.3));
}

// The height a film shows from how much the drops' domes stand above its edge: its first fraction of a millimetre rises a few times as steeply, so the
// edge stands up like a bead of glue rather than thinning out.
float Beaded(float h)
{
    return h > 0 && Bead.x > 0 ? h + Bead.y * Bead.x * (1 - exp(-h / Bead.x)) : h;
}

// A soft light seen in a reflection: bright where the reflection points within about its size of it.
float Softbox(float3 r, float3 at, float size)
{
    return smoothstep(1 - size, 1 - size * 0.3, dot(r, normalize(at)));
}

// What a wet surface mirrors, by where its reflection points (across, up and back toward the camera): a dim room, brighter above, with a studio's soft
// lights in it (a key up to the right, a fill on the left, a rim above behind, a broad one behind the camera), and some of the picture round it. So bumps
// that face any way catch a light, as the game's own glossy things mirror the lights of the place.
float3 Mirrored(float2 uv, float3 n, float3 v)
{
    float3 r = reflect(-v, n);
    float3 rv = float3(dot(r, Right.xyz), dot(r, Up.xyz), dot(r, v));
    float room = lerp(0.7, 1.0, smoothstep(-0.5, 0.8, rv.y));
    float lights = Softbox(rv, float3(0.5, 0.62, 0.6), 0.008) * 3.2 + Softbox(rv, float3(-0.85, 0.3, 0.45), 0.012) * 1.6
                 + Softbox(rv, float3(0.05, 0.8, -0.6), 0.02) * 1.8 + Softbox(rv, float3(0.2, 0.3, 0.93), 0.06) * 0.15
                 + Softbox(rv, float3(0.9, -0.1, 0.4), 0.006) * 1.6 + Softbox(rv, float3(-0.3, 0.75, 0.6), 0.004) * 3.0;
    float2 bend = float2(rv.x, -rv.y);
    float3 seen = Scene.Sample(Linear, saturate(uv + bend * 0.06)).rgb;
    return lerp(float3(1, 1, 1) * (room + lights), seen * 1.2, 0.08);
}

// Highlights of the light on a wet surface: a sharp core and a softer glow round it.
float Shine(float3 n, float3 v, float3 l)
{
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h));
    return pow(nh, Shade.z) * Shade.w * 0.25 + pow(nh, Shade.z * 8) * Shade.w * 2.2;
}

// The cum's own colour at a pixel: where its drops are; where the smoothing took the film past them (its edge, a crease), the colour of the film round it;
// else the usual. Never black: the colour is not smoothed with the film, and a film with no colour of its own would be drawn black.
float3 ColourAt(int2 at, int reach)
{
    float4 cc = Colours.Load(int3(at, 0));
    if (cc.a < 1e-7)
    {
        cc = Colours.Load(int3(at + int2(reach, 0), 0)) + Colours.Load(int3(at - int2(reach, 0), 0))
           + Colours.Load(int3(at + int2(0, reach), 0)) + Colours.Load(int3(at - int2(0, reach), 0));
    }
    return cc.a > 1e-7 ? saturate(cc.rgb / cc.a) : float3(0.95, 0.94, 0.9);
}

// Landed cum over what is under it.
float3 FilmOver(int2 at, float2 uv, float4 f, float3 under, float light, float3 tint, float3 l)
{
    float h = Beaded(f.w - Sheet.x);
    float4 s = SeenAt(at);
    float3 v = normalize(EYEc - s.xyz);
    // The way the skin under it faces: the drops' own, together; where films facing opposite ways meet (across a fold), toward the camera.
    float3 skin = dot(f.xyz, f.xyz) > 1e-14 ? normalize(f.xyz) : v;

    // The film's slope, from its height next door over the ground it lies on (the side whose ground is nearer, not across an edge).
    float3 g = 0;
    {
        float4 sr = SeenAt(at + int2(1, 0)), sl = SeenAt(at - int2(1, 0));
        float4 sd = SeenAt(at + int2(0, 1)), su = SeenAt(at - int2(0, 1));
        float hr = Beaded(FilmMap.Load(int3(at + int2(1, 0), 0)).w - Sheet.x), hl = Beaded(FilmMap.Load(int3(at - int2(1, 0), 0)).w - Sheet.x);
        float hd = Beaded(FilmMap.Load(int3(at + int2(0, 1), 0)).w - Sheet.x), hu = Beaded(FilmMap.Load(int3(at - int2(0, 1), 0)).w - Sheet.x);
        float3 dx, dy;
        float hx, hy;
        float reach = 0.004 + 0.002 * length(EYEc - s.xyz);
        bool rOk = sr.w > 0 && length(sr.xyz - s.xyz) < reach, lOk = sl.w > 0 && length(sl.xyz - s.xyz) < reach;
        bool dOk = sd.w > 0 && length(sd.xyz - s.xyz) < reach, uOk = su.w > 0 && length(su.xyz - s.xyz) < reach;
        if (rOk && lOk) { dx = (sr.xyz - sl.xyz) * 0.5; hx = (hr - hl) * 0.5; }
        else if (rOk) { dx = sr.xyz - s.xyz; hx = hr - h; }
        else if (lOk) { dx = s.xyz - sl.xyz; hx = h - hl; }
        else { dx = 0; hx = 0; }
        if (dOk && uOk) { dy = (sd.xyz - su.xyz) * 0.5; hy = (hd - hu) * 0.5; }
        else if (dOk) { dy = sd.xyz - s.xyz; hy = hd - h; }
        else if (uOk) { dy = s.xyz - su.xyz; hy = h - hu; }
        else { dy = 0; hy = 0; }
        float3 tx = dx - skin * dot(dx, skin);
        float3 ty = dy - skin * dot(dy, skin);
        float a = dot(tx, tx), b = dot(tx, ty), c = dot(ty, ty);
        float det = a * c - b * b;
        if (det > 1e-18) g = ((c * hx - b * hy) * tx + (a * hy - b * hx) * ty) / det;
    }
    float3 bent = skin - g * Sheet.y;
    float3 n = dot(bent, bent) > 1e-14 ? normalize(bent) : skin;
    if (dot(n, v) < 0.08) n = normalize(n + v * (0.16 - dot(n, v)));

    // Light that goes through it to the skin and back; the rest is the glue itself: mostly the room mirrored in it, tinted by its colour (as the game's
    // own glossy glue is), a little milk lit by the light round about and by its own slope.
    float through = exp(-Film.x * h);
    float wrap = saturate((dot(n, l) + 0.55) / 1.55);
    float3 base = ColourAt(at, max((int)(Cover.w * 2), 2));
    float3 milk = base * tint * light * (Sheet.z + (1 - Sheet.z) * wrap);
    // Thick cum is a cream that light goes into, not a mirror: it mirrors the room a little, most at a slant.
    float nv0 = saturate(dot(n, v));
    float3 room = Mirrored(uv, n, v) * base * tint * max(light, 0.5);
    float3 glue = lerp(milk, room, Bead.z + 0.25 * pow(1 - nv0, 5));
    // Clear at its rim, as glue is where it runs thin: only its shine shows there.
    float solid = (1 - through) * smoothstep(0, Film.y * 2, h);
    float3 colour = lerp(under * lerp(float3(1, 1, 1), base, 0.2 * smoothstep(0, Bead.x * 0.1, h)), glue, solid);

    // Darker where it lies lower than the film round it: in a crease between two runs, and at the foot of a thick blob where it meets the skin.
    int reach = max((int)(Cover.w * 1.5), 2);
    float around = (FilmMap.Load(int3(at + int2(reach, 0), 0)).w + FilmMap.Load(int3(at - int2(reach, 0), 0)).w
                  + FilmMap.Load(int3(at + int2(0, reach), 0)).w + FilmMap.Load(int3(at - int2(0, reach), 0)).w) * 0.25 - Sheet.x;
    around = Beaded(max(around, 0));
    colour *= 1 - Film.w * saturate((around - h) / (Film.y * 12)) * saturate(h / (Film.y * 3));

    // Where it is thin it still mirrors, more at a slant: a clear wet rim. And the light's highlight on it; a film too thin to see shines less.
    float wet = smoothstep(Film.y * 0.25, Film.y * 2.5, h);
    float nv = saturate(dot(n, v));
    colour += room * (0.03 + 0.25 * pow(1 - nv, 5)) * wet * through;
    colour += Shine(n, v, l) * light * tint * wet;
    return colour;
}

// Cum in the air over what is behind it.
float3 AirOver(int2 at, float2 uv, float2 here, float3 under, float light, float3 tint, float3 l, out float cover)
{
    float thick = here.y;
    cover = smoothstep(Cover.x, Cover.y, thick);
    // Its slope over a few pixels each way, so the drops a rope is made of read as one smooth surface (the side that stays on it, not across its edge).
    float t = SurfaceAt(at);
    float3 p = PosAt(at, t);
    int w = 2;
    float tr = SurfaceAt(at + int2(w, 0));
    float tl = SurfaceAt(at - int2(w, 0));
    float td = SurfaceAt(at + int2(0, w));
    float tu = SurfaceAt(at - int2(0, w));
    float3 view = normalize(EYEc - p);
    float3 dx, dy;
    float near = 0.004 + 0.004 * t;
    bool rightOk = abs(tr - t) < near, leftOk = abs(tl - t) < near, downOk = abs(td - t) < near, upOk = abs(tu - t) < near;
    if (rightOk && leftOk) dx = PosAt(at + int2(w, 0), tr) - PosAt(at - int2(w, 0), tl);
    else if (rightOk) dx = PosAt(at + int2(w, 0), tr) - p;
    else if (leftOk) dx = p - PosAt(at - int2(w, 0), tl);
    else dx = Right.xyz;
    if (downOk && upOk) dy = PosAt(at + int2(0, w), td) - PosAt(at - int2(0, w), tu);
    else if (downOk) dy = PosAt(at + int2(0, w), td) - p;
    else if (upOk) dy = p - PosAt(at - int2(0, w), tu);
    else dy = -Up.xyz;
    float3 n = cross(dy, dx);
    n = dot(n, n) > 1e-20 ? normalize(n) : view;
    if (dot(n, view) < 0) n = -n;

    // Its colour where a drop is; in a gap the smoothing filled, the colour of the drops round it.
    float3 base = ColourAt(at, max((int)Cover.z, 1));
    // What is behind a drop in the air is not what lights it: only a little of that colour.
    tint = lerp(float3(1, 1, 1), tint, 0.3);

    float2 bend = float2(dot(n, Right.xyz), -dot(n, Up.xyz));
    float3 behind = Scene.Sample(Linear, saturate(uv + bend * Shade.y * saturate(thick * 60) * 0.02)).rgb;
    float wrap = saturate((dot(n, l) + 0.6) / 1.6);
    float3 lit = base * tint * light * (Light.w + (1 - Light.w) * wrap);
    // A rope in the air is milky through: its thickness is spread by the smoothing, so it counts for more here than on skin.
    float milky = 1 - exp(-Shade.x * 3 * thick);
    float3 colour = lerp(behind * lerp(float3(1, 1, 1), base, 0.5), lit, milky);
    // Milky in the air: it mirrors less than a film lying on skin, most at its edges.
    float mirror = 0.04 + 0.25 * pow(1 - saturate(dot(n, view)), 5);
    colour = colour * (1 - mirror * 0.5) + (Mirrored(uv, n, view) * base * max(light, 0.5) * mirror + Shine(n, view, l) * light) * tint;
    return lerp(under, colour, cover);
}

float4 CompositePS(float4 pos : SV_Position) : SV_Target
{
    UseCamera();
    int2 at = int2(pos.xy);
    float2 uv = pos.xy * Screen.zw;
    float4 f = FilmMap.Load(int3(at, 0));
    float2 here = Smooth.Load(int3(at, 0));
    bool film = f.w > Sheet.x && DepthMap.w > 0.5;
    bool air = here.x < 1e5 && here.y > Cover.x;
    if (!film && !air) discard;

    float3 colour = Scene.Load(int3(at, 0)).rgb;
    float4 lightOf = LightOf(uv);
    float light = lightOf.w;
    float3 tint = lightOf.xyz;
    float3 l = normalize(Light.xyz);
    if (film) colour = FilmOver(at, uv, f, colour, light, tint, l);
    if (air)
    {
        // Cum in the air in front of the scene (and of any film on it) covers it; behind the scene it was already left out. What is behind it says
        // little of the light on it (a dark room behind a lit drop), so it is lit as at least fairly bright.
        float cover;
        colour = AirOver(at, uv, here, colour, max(light, 0.85), tint, l, cover);
    }
    return float4(colour, 1);
}

// ---- Glue models: the cum as one thick surface in 3D ----
// Each piece is a soft blob, a ball or a rod from A to B, reaching A.W (B.W at B), flattened along N by N.W where it lies on skin. Their strengths add up
// and the glue's surface stands where the sum reaches Glue.Z, so blobs that come near each other run together (metaballs, as glue mods are made). Found
// for each pixel by walking along its view through the pieces listed for its tile of the picture.
StructuredBuffer<uint2> Tiles : register(t10);    // for each tile of 16 by 16 pixels: where its list starts in TileItems, how long it is
StructuredBuffer<uint> TileItems : register(t11);
Texture2D<float4> Shifts : register(t12);         // for each landed piece (128 to a row): how far it is moved onto the surface the game drew

// Each landed piece, moved along the view onto the surface the game drew where its middle is seen.
float4 SnapAllPS(float4 pos : SV_Position) : SV_Target
{
    UseCamera();
    uint i = (uint)pos.y * 128 + (uint)pos.x;
    if (i >= (uint)Glue.x || DepthMap.w < 0.5) return 0;
    Piece p = Pieces[i];
    if (p.D.x < 1.5) return 0;
    return SnapOf((p.A.xyz + p.B.xyz) * 0.5, Facing(p));
}

// One piece's strength at a point; adds to grad which way it grows.
float GlueWeight(Piece p, float3 moved, float3 q, inout float3 grad)
{
    float3 n = Facing(p);
    bool landed = p.D.x > 1.5;
    float f = landed ? clamp(p.N.w, 0.15, 1.0) : 1.0;
    // A landed blob stands a little out of the skin it was moved onto, so it sits on it like a bead, not half in it.
    float3 lift = landed ? n * (0.2 * f * p.A.w) : 0;
    float3 a = p.A.xyz + moved + lift;
    float3 ab = p.B.xyz - p.A.xyz;
    float ll = dot(ab, ab);
    float u = ll > 1e-12 ? saturate(dot(q - a, ab) / ll) : 0;
    float3 d = q - (a + ab * u);
    float r = max(lerp(p.A.w, p.B.w, u), 1e-5);
    float dn = dot(d, n);
    float squash = 1 / (f * f) - 1;
    float x2 = (dot(d, d) + dn * dn * squash) / (r * r);
    if (x2 >= 1) return 0;
    float k = 1 - x2;
    grad += -6 * k * k * (d + n * dn * squash) / (r * r);
    return k * k * k;
}

// Where a ray enters and leaves a rod from pa to pb of radius r, flattened to f of that along n (the space stretched along n makes it round, and the ray
// keeps its parameter); x > y where it misses. A piece has no strength outside its own rod, so the view need only be walked where it is inside one.
float2 RodSpan(float3 ro, float3 rd, float3 pa, float3 pb, float r, float3 n, float f)
{
    float k = 1.0 / max(f, 0.02) - 1.0;
    float3 oa = ro - pa, ba = pb - pa, d = rd;
    oa += n * dot(oa, n) * k;
    ba += n * dot(ba, n) * k;
    d += n * dot(d, n) * k;
    float dd = dot(d, d);
    float2 span = float2(1e9, -1e9);
    // Its two round ends.
    [unroll] for (int e = 0; e < 2; e++)
    {
        float3 oc = e == 0 ? oa : oa - ba;
        float b = dot(oc, d);
        float h = b * b - dd * (dot(oc, oc) - r * r);
        if (h >= 0)
        {
            h = sqrt(h);
            span = float2(min(span.x, (-b - h) / dd), max(span.y, (-b + h) / dd));
        }
    }
    // The tube between them.
    float baba = dot(ba, ba);
    if (baba > 1e-12)
    {
        float bard = dot(ba, d), baoa = dot(ba, oa);
        float a = baba * dd - bard * bard;
        float b = baba * dot(d, oa) - baoa * bard;
        float c = baba * dot(oa, oa) - baoa * baoa - r * r * baba;
        float h = b * b - a * c;
        if (h >= 0 && a > 1e-12)
        {
            h = sqrt(h);
            float2 tube = float2((-b - h) / a, (-b + h) / a);
            if (abs(bard) > 1e-12)
            {
                float2 ends = float2(-baoa, baba - baoa) / bard;
                tube = float2(max(tube.x, min(ends.x, ends.y)), min(tube.y, max(ends.x, ends.y)));
            }
            else if (baoa < 0 || baoa > baba)
            {
                tube = float2(1e9, -1e9);
            }
            if (tube.x <= tube.y) span = float2(min(span.x, tube.x), max(span.y, tube.y));
        }
    }
    return span;
}

#define GLUE_MOST 48

float4 GluePS(float4 pos : SV_Position) : SV_Target
{
    UseCamera();
    uint2 tile = uint2(pos.xy) / 16;
    uint2 list = Tiles[tile.y * (uint)Glue.y + tile.x];
    if (list.y == 0) discard;
    float3 ro = EYEc;
    float3 rd = RayDir(pos.xy);
    float scene = DepthMap.w > 0.5 ? SceneT(pos.xy, rd) : 1e9;
    float limit = scene + 0.003;

    // The pieces this pixel's view goes through, and where it is inside each: the nearest first, as each tile's list starts with the pieces nearest the
    // camera.
    uint near[GLUE_MOST];
    float3 moved[GLUE_MOST];
    float2 inside[GLUE_MOST];
    int count = 0;
    float from = 1e9, to = 0;
    [loop] for (uint k = 0; k < list.y && count < GLUE_MOST; k++)
    {
        uint i = TileItems[list.x + k];
        Piece p = Pieces[i];
        bool landed = p.D.x > 1.5;
        // Moved as it was onto the surface drawn; in the air, as the landed drop it hangs on was.
        uint mover = landed ? i : p.D.w > 0.5 ? (uint)p.D.w - 1 : 0xffffffff;
        float3 sh = mover != 0xffffffff ? Shifts.Load(int3(mover % 128, mover / 128, 0)).xyz : 0;
        float3 a = p.A.xyz + sh, b = p.B.xyz + sh;
        // First the ball round all of it, which is quick. Both from the point of the view nearest the piece, not from the camera: a millimetre
        // against metres is lost in a float.
        float3 oc = ro - (a + b) * 0.5;
        float rad = length(b - a) * 0.5 + max(p.A.w, p.B.w) * 1.2;
        float bq = dot(oc, rd);
        float3 side = oc - rd * bq;
        if (dot(side, side) > rad * rad) continue;
        float3 facing = Facing(p);
        float f = landed ? clamp(p.N.w, 0.15, 1.0) : 1.0;
        float3 lift = landed ? facing * (0.2 * f * p.A.w) : 0;
        float2 e = RodSpan(ro - rd * bq, rd, a + lift, b + lift, max(p.A.w, p.B.w), facing, f) - bq;
        if (e.x > e.y || e.y <= 0 || e.x > limit) continue;
        e.x = max(e.x, 0);
        near[count] = i;
        moved[count] = sh;
        inside[count] = e;
        count++;
        from = min(from, e.x);
        to = max(to, e.y);
    }
    if (count == 0) discard;
    to = min(to, limit);
    if (to <= from) discard;

    // Walked in only where it is inside some piece (over the stretches between them in one go), in steps small against the pieces it is in there and
    // never past where the next one begins, so thin glue is not stepped over; then closed in on where the strength reaches the surface.
    float t = from, before = from;
    bool hit = false;
    [loop] for (int s = 0; s < 160 + GLUE_MOST; s++)
    {
        float sum = 0, shortest = 1e9, ahead = 1e9;
        float3 g = 0;
        [loop] for (int c = 0; c < count; c++)
        {
            float2 e = inside[c];
            if (t < e.x) { ahead = min(ahead, e.x); continue; }
            if (t > e.y) continue;
            sum += GlueWeight(Pieces[near[c]], moved[c], ro + rd * t, g);
            shortest = min(shortest, e.y - e.x);
        }
        if (sum >= Glue.z) { hit = true; break; }
        if (t >= to) break;
        before = t;
        t = min(shortest < 1e8 ? min(t + clamp(shortest / 12, 0.0001, 0.004), ahead) : ahead, to);
    }
    if (!hit) discard;
    float lo = before, hi = t;
    [unroll] for (int b2 = 0; b2 < 6; b2++)
    {
        float mid = (lo + hi) * 0.5;
        float sum = 0;
        float3 g = 0;
        [loop] for (int c = 0; c < count; c++)
        {
            if (mid >= inside[c].x && mid <= inside[c].y)
                sum += GlueWeight(Pieces[near[c]], moved[c], ro + rd * mid, g);
        }
        if (sum >= Glue.z) hi = mid; else lo = mid;
    }
    float tHit = hi;
    // Inside what the scene shows there: hidden, as glue sinks into skin at its edge.
    if (tHit > scene + 0.0015) discard;

    float3 at = ro + rd * tHit;
    float3 grad = 0, colourSum = 0;
    float weightSum = 0, airSum = 0;
    [loop] for (int c = 0; c < count; c++)
    {
        if (tHit < inside[c].x || tHit > inside[c].y) continue;
        Piece q = Pieces[near[c]];
        float w = GlueWeight(q, moved[c], at, grad);
        colourSum += q.C.rgb * w;
        weightSum += w;
        airSum += q.D.x < 1.5 ? w : 0;
    }
    float inAir = weightSum > 1e-6 ? airSum / weightSum : 0;
    float3 v = -rd;
    float3 n = dot(grad, grad) > 1e-20 ? -normalize(grad) : v;
    if (dot(n, v) < 0.05) n = normalize(n + v * (0.1 - dot(n, v)));
    float3 base = weightSum > 1e-6 ? saturate(colourSum / weightSum) : float3(0.95, 0.94, 0.9);

    // How much glue the view goes through: on from the surface until out of it, or to the scene behind.
    float tt = tHit;
    [loop] for (int s2 = 0; s2 < 24; s2++)
    {
        tt += 0.0005;
        if (tt > scene) break;
        float sum = 0;
        float3 g = 0;
        [loop] for (int c = 0; c < count; c++)
        {
            if (tt >= inside[c].x && tt <= inside[c].y)
                sum += GlueWeight(Pieces[near[c]], moved[c], ro + rd * tt, g);
        }
        if (sum < Glue.z) break;
    }
    float thick = max(min(tt, scene) - tHit, 0);

    // Thick cum: a cream that light goes into, lit by the light round about, a little wet shine; see-through only where the view crosses little of it.
    float2 uv = pos.xy * Screen.zw;
    float3 under = Scene.Load(int3(pos.xy, 0)).rgb;
    float surround;
    float4 lightOf = GlueLight(pos.xy, tHit, surround);
    // What is behind glue in the air, or at an edge with only the room far behind it, is not what lights it: there it is lit as at least fairly bright,
    // takes little of that colour, and is milkier.
    float apart = max(inAir, 1 - surround);
    float light = lerp(lightOf.w, max(lightOf.w, 0.85), apart);
    float3 tint = lerp(lightOf.xyz, lerp(float3(1, 1, 1), lightOf.xyz, 0.3), apart);
    // Cum, not glass or metal: light goes into it and spreads, so it is a soft milk lit nearly all round (only a little darker where it turns from the
    // light, a little lighter where it is thick), milky even at its thin edge, with a soft wet sheen and only a faint mirror at a slant.
    float3 l = normalize(Light.xyz);
    float wrap = saturate((dot(n, l) + 0.8) / 1.8);
    float glow = saturate(thick / 0.006);
    float3 milk = base * tint * light * (0.78 + 0.16 * wrap + 0.08 * glow);
    float nv = saturate(dot(n, v));
    float3 room = Mirrored(uv, n, v) * base * tint * max(light, 0.5);
    float3 glue = lerp(milk, room, 0.02 + 0.1 * pow(1 - nv, 5));
    float solid = max(1 - exp(-Glue.w * thick * (1 + 2 * apart)), 0.62);
    float3 colour = lerp(under * lerp(float3(1, 1, 1), base, 0.25), glue, solid);
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h));
    colour += (pow(nh, 24) * 0.1 + pow(nh, 160) * 0.22) * light * tint;
    return float4(colour, 1);
}
""";
}
