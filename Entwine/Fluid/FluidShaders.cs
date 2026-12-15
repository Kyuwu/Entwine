namespace Entwine.Fluid;

/// <summary>
/// The liquid drawer's shaders, compiled when it first draws. The drops are traced as balls (flattened on skin and on the floor) and as rods between the
/// drops of a string, each pixel keeping the nearest; that distance is smoothed so neighbouring drops run together into one surface, which is then lit and
/// laid over the game's picture, milky where it is thick and showing what is behind it where it is thin.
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
    float4 DepthMap;   // the depth texture's scale against the screen (x, y), its values flipped (z), hidden behind the scene (w)
    float4 Flags;      // the matrix gives reversed depth (x), the background's depth after flipping (y)
    float4 Shade;      // how quickly it turns milky (per metre), refraction, gloss, shine
    float4 Light;      // xyz: toward the light; w: ambient
    float4 Blur;       // direction (x, y), the radius in pixels at one metre (z), how sharply a depth step stops the smoothing (w)
    float4 Right;      // the camera's right, in the world
    float4 Up;         // the camera's up, in the world
};

struct Piece { float4 A; float4 B; float4 N; float4 C; };
StructuredBuffer<Piece> Pieces : register(t0);
Texture2D<float> SceneDepth : register(t1);

float3 RayDir(float2 pixel)
{
    float2 ndc = float2(pixel.x * Screen.z * 2 - 1, 1 - pixel.y * Screen.w * 2);
    float4 w = mul(float4(ndc, 0.5, 1), InvViewProj);
    return normalize(w.xyz / w.w - Eye.xyz);
}

float SceneT(float2 pixel, float3 rd)
{
    int2 at = int2(pixel * DepthMap.xy);
    float d = SceneDepth.Load(int3(at, 0));
    if (DepthMap.z > 0.5) d = 1 - d;
    if (abs(d - Flags.y) < 1e-7) return 1e9;
    float2 ndc = float2(pixel.x * Screen.z * 2 - 1, 1 - pixel.y * Screen.w * 2);
    float4 w = mul(float4(ndc, d, 1), InvViewProj);
    if (abs(w.w) < 1e-12) return 1e9;
    float3 p = w.xyz / w.w;
    return dot(p - Eye.xyz, rd);
}

float2 Ellipsoid(float3 ro, float3 rd, float3 c, float r, float3 n, float f)
{
    float3 o = ro - c;
    float k = 1.0 / max(f, 0.05) - 1.0;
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

float Capsule(float3 ro, float3 rd, float3 pa, float3 pb, float r)
{
    float3 ba = pb - pa;
    float3 oa = ro - pa;
    float baba = dot(ba, ba);
    float bard = dot(ba, rd);
    float baoa = dot(ba, oa);
    float rdoa = dot(rd, oa);
    float oaoa = dot(oa, oa);
    float a = baba - bard * bard;
    float b = baba * rdoa - baoa * bard;
    float c = baba * oaoa - baoa * baoa - r * r * baba;
    float h = b * b - a * c;
    if (h >= 0.0 && abs(a) > 1e-12)
    {
        float t = (-b - sqrt(h)) / a;
        float y = baoa + t * bard;
        if (y > 0.0 && y < baba) return t;
        float3 oc = (y <= 0.0) ? oa : ro - pb;
        b = dot(rd, oc);
        c = dot(oc, oc) - r * r;
        h = b * b - c;
        if (h > 0.0) return -b - sqrt(h);
    }
    return -1.0;
}

struct V2P { float4 pos : SV_Position; nointerpolation uint id : PIECE; };

V2P SplatVS(uint v : SV_VertexID, uint i : SV_InstanceID)
{
    Piece p = Pieces[i];
    float3 mid = (p.A.xyz + p.B.xyz) * 0.5;
    float size = length(p.B.xyz - p.A.xyz) * 0.5 + max(p.A.w, p.B.w);
    float3 toEye = Eye.xyz - mid;
    float far = length(toEye);
    toEye = far > 1e-5 ? toEye / far : float3(0, 0, 1);
    float3 side = normalize(cross(abs(toEye.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0), toEye));
    float3 up = cross(toEye, side);
    float2 c = float2((v & 1) ? 1 : -1, (v & 2) ? 1 : -1);
    float pull = min(size, far * 0.5);
    float grow = far > pull ? far / (far - pull) : 1;
    float3 w = mid + toEye * pull + (side * c.x + up * c.y) * size * 1.1 / grow;
    V2P o;
    o.pos = mul(float4(w, 1), ViewProj);
    o.id = i;
    return o;
}

struct SplatOut { float dist : SV_Target0; float thick : SV_Target1; float4 colour : SV_Target2; };

SplatOut SplatPS(V2P i)
{
    Piece p = Pieces[i.id];
    float3 rd = RayDir(i.pos.xy);
    float3 ro = Eye.xyz;
    float t0, t1;
    if (p.N.w > 0)
    {
        float2 t = Ellipsoid(ro, rd, p.A.xyz, p.A.w, p.N.xyz, p.N.w);
        if (t.x <= 0) discard;
        t0 = t.x;
        t1 = t.y;
    }
    else
    {
        float r = 0.5 * (p.A.w + p.B.w);
        float t = Capsule(ro, rd, p.A.xyz, p.B.xyz, r);
        if (t <= 0) discard;
        t0 = t;
        t1 = t + r * 1.6;
    }
    if (DepthMap.w > 0.5)
    {
        float scene = SceneT(i.pos.xy, rd);
        if (t0 > scene + 0.002) discard;
        t1 = min(t1, scene + 0.002);
    }
    float chord = max(t1 - t0, 0.0003);
    SplatOut o;
    o.dist = t0;
    o.thick = chord;
    o.colour = float4(p.C.rgb * chord, chord);
    return o;
}

float4 FullVS(uint v : SV_VertexID) : SV_Position
{
    float2 uv = float2((v << 1) & 2, v & 2);
    return float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
}

Texture2D<float> Dist : register(t0);

float BlurPS(float4 pos : SV_Position) : SV_Target
{
    int2 at = int2(pos.xy);
    float c = Dist.Load(int3(at, 0));
    if (c > 1e5) return c;
    float radius = clamp(Blur.z / max(c, 0.05), 1.0, 24.0);
    float sum = c;
    float weights = 1;
    [unroll] for (int k = 1; k <= 8; k++)
    {
        float2 step = Blur.xy * (k * radius / 8.0);
        float s1 = Dist.Load(int3(at + int2(step), 0));
        float s2 = Dist.Load(int3(at - int2(step), 0));
        float g = exp(-k * k / 18.0);
        float d1 = (s1 - c) * Blur.w;
        float d2 = (s2 - c) * Blur.w;
        float w1 = s1 < 1e5 ? g * exp(-d1 * d1) : 0;
        float w2 = s2 < 1e5 ? g * exp(-d2 * d2) : 0;
        sum += s1 * w1 + s2 * w2;
        weights += w1 + w2;
    }
    return sum / weights;
}

Texture2D<float> Smooth : register(t0);
Texture2D<float> Thick : register(t1);
Texture2D<float4> Colours : register(t2);
Texture2D<float4> Scene : register(t3);
SamplerState Linear : register(s0);

float3 PosAt(int2 at, float t)
{
    return Eye.xyz + RayDir(float2(at) + 0.5) * t;
}

float4 CompositePS(float4 pos : SV_Position) : SV_Target
{
    int2 at = int2(pos.xy);
    float t = Smooth.Load(int3(at, 0));
    if (t > 1e5) discard;

    float3 p = PosAt(at, t);
    float tr = Smooth.Load(int3(at + int2(1, 0), 0));
    float tl = Smooth.Load(int3(at - int2(1, 0), 0));
    float td = Smooth.Load(int3(at + int2(0, 1), 0));
    float tu = Smooth.Load(int3(at - int2(0, 1), 0));
    float3 view = normalize(Eye.xyz - p);
    float3 dx, dy;
    bool rightOk = tr < 1e5, leftOk = tl < 1e5, downOk = td < 1e5, upOk = tu < 1e5;
    if (rightOk && (!leftOk || abs(tr - t) < abs(tl - t))) dx = PosAt(at + int2(1, 0), tr) - p;
    else if (leftOk) dx = p - PosAt(at - int2(1, 0), tl);
    else dx = Right.xyz;
    if (downOk && (!upOk || abs(td - t) < abs(tu - t))) dy = PosAt(at + int2(0, 1), td) - p;
    else if (upOk) dy = p - PosAt(at - int2(0, 1), tu);
    else dy = -Up.xyz;
    float3 n = cross(dy, dx);
    n = dot(n, n) > 1e-20 ? normalize(n) : view;
    if (dot(n, view) < 0) n = -n;

    float thick = Thick.Load(int3(at, 0));
    float4 cc = Colours.Load(int3(at, 0));
    float3 base = cc.a > 1e-7 ? cc.rgb / cc.a : float3(0.95, 0.94, 0.9);

    float2 uv = pos.xy * Screen.zw;
    float2 bend = float2(dot(n, Right.xyz), -dot(n, Up.xyz));
    float3 behind = Scene.Sample(Linear, uv + bend * Shade.y * saturate(thick * 60) * 0.02).rgb;
    float3 around = (Scene.Sample(Linear, uv + float2(0.025, 0)).rgb + Scene.Sample(Linear, uv - float2(0.025, 0)).rgb
                   + Scene.Sample(Linear, uv + float2(0, 0.025)).rgb + Scene.Sample(Linear, uv - float2(0, 0.025)).rgb) * 0.25;
    float lum = dot(around, float3(0.299, 0.587, 0.114));

    float3 l = normalize(Light.xyz);
    float wrap = saturate((dot(n, l) + 0.6) / 1.6);
    float3 lit = base * (Light.w + (1 - Light.w) * wrap) * (0.5 + 0.8 * lum);
    float3 h = normalize(l + view);
    float nh = saturate(dot(n, h));
    float spec = pow(nh, Shade.z) * Shade.w + pow(nh, Shade.z * 16) * Shade.w * 4;
    float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(n, view)), 5);
    float milky = 1 - exp(-Shade.x * thick);
    float3 colour = lerp(behind * lerp(float3(1, 1, 1), base, 0.5), lit, milky) + (spec + fresnel * 0.3) * (0.35 + 0.8 * lum);
    float edge = saturate(thick * 500);
    return float4(colour * edge, edge);
}
""";
}
