// Draws somebody of a preview as themselves. Compiled ahead into the .cso files beside it: dotnet run tools/shaders.cs
// Of the eye the last number is how high the floor is.
cbuffer Seen : register(b0) { float4 Across, Up, Deep, Away; float4 Eye; };
cbuffer Bones : register(b1) { float4 Rows[3 * 768]; };
cbuffer Surface : register(b2) { int Kind, HasDiffuse, HasIndex, TableRows; float4 Tint; };
cbuffer Somebody : register(b3) { float4 Role, Fade, Skin, Hair, Strands, Iris; int Shadow, Times; int2 Unused; };
Texture2D Normal : register(t0);
Texture2D Mask : register(t1);
Texture2D Index : register(t2);
Texture2D Diffuse : register(t3);
Texture2D Table : register(t4);
Texture2DMS<float4, 4> Drawn : register(t0);
SamplerState Smooth : register(s0);
SamplerState Nearest : register(s1);

static const int Gear = 0, SkinKind = 1, HairKind = 2, EyeKind = 3, Lashes = 4, Plain = 5, Light = 6, Sheer = 8, SheerSolid = 9;

// What is this solid of clothes that let see through them is no different from any others: a jacket may say so too.
static const float Whole = 0.9;

struct Corner { float3 at : POSITION; float3 facing : NORMAL; float2 uv : TEXCOORD0; uint4 bones : BLENDINDICES0; float4 shares : BLENDWEIGHT0; };
struct Shown { float4 place : SV_Position; float3 at : TEXCOORD1; float3 facing : NORMAL; float2 uv : TEXCOORD0; };

Shown BodyVS(Corner v)
{
    float4 x = 0, y = 0, z = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        uint row = 3 * v.bones[i];
        x += Rows[row] * v.shares[i];
        y += Rows[row + 1] * v.shares[i];
        z += Rows[row + 2] * v.shares[i];
    }

    Shown o;
    float4 from = float4(v.at, 1);
    float4 at = float4(dot(x, from), dot(y, from), dot(z, from), 1);
    o.facing = float3(dot(x.xyz, v.facing), dot(y.xyz, v.facing), dot(z.xyz, v.facing));
    if (Shadow > 0)
    {
        float2 back = normalize(Eye.xz - at.xz);
        at.xz += (at.y - Eye.w) * (float2(back.y, -back.x) * 0.22 - back * 0.12);
        at.y = Eye.w;
    }

    o.at = at.xyz;
    o.uv = v.uv;
    o.place = float4(dot(Across, at), dot(Up, at), dot(Deep, at), dot(Away, at));

    // What is thin lies so close on the skin that the two would take turns: it counts as a little nearer.
    if (Kind >= Sheer && Shadow == 0)
    {
        float4 near = at + float4(normalize(Eye.xyz - at.xyz) * 0.004, 0);
        o.place.z = dot(Deep, near) / dot(Away, near) * o.place.w;
    }

    return o;
}

// The way a surface faces with its own small folds, which are on a texture that lies on it as the other ones do.
float3 Folded(float3 facing, float3 at, float2 uv, float2 folds)
{
    float3 acrossAt = cross(ddy(at), facing), downAt = cross(facing, ddx(at));
    float2 across = ddx(uv), down = ddy(uv);
    float3 along = acrossAt * across.x + downAt * down.x, over = acrossAt * across.y + downAt * down.y;
    float size = max(dot(along, along), dot(over, over));
    if (size < 1e-20)
        return facing;
    size = rsqrt(size);
    float2 way = (folds * 2 - 1) * 0.8;
    return normalize(facing + along * size * way.x + over * size * way.y);
}

float4 BodyPS(Shown i, bool front : SV_IsFrontFace) : SV_Target
{
    if (Shadow > 0)
        return float4(0, 0, 0, 0.38 * Fade.a);
    if (Kind == Light)
        return float4(Role.rgb, Role.a * Fade.a * pow(saturate(1 - i.uv.x), 1.5));

    float3 facing = i.facing, colour = Tint.rgb;
    float solid = 1, gloss = 0, open = 1;
    float2 folds = 0.5;
    if (Kind == Plain)
    {
        facing = cross(ddx(i.at), ddy(i.at));
        colour *= colour;
    }
    else
    {
        float4 normal = Normal.Sample(Smooth, i.uv), mask = Mask.Sample(Smooth, i.uv);
        facing = front ? facing : -facing;
        folds = normal.rg;
        if (Kind == Gear || Kind >= Sheer)
        {
            solid = normal.b;
            colour = 0.5;
            if (HasIndex && TableRows == 32)
            {
                float2 index = Index.Sample(Nearest, i.uv).rg;
                int pair = 2 * (int)round(index.r * 15);
                colour = lerp(Table.Load(int3(0, pair + 1, 0)).rgb, Table.Load(int3(0, pair, 0)).rgb, index.g);
            }
            else if (TableRows == 16)
                colour = Table.Load(int3(0, (int)round(normal.a * 15), 0)).rgb;
            if (HasDiffuse)
            {
                float3 painted = Diffuse.Sample(Smooth, i.uv).rgb;
                colour *= painted * painted;
            }

            // Where cloth lies in folds it is darker; the older kind of clothes has something else there.
            open = lerp(1, mask.b, Tint.a);
            gloss = 0.10 * saturate(1.2 - mask.g * Tint.a);
        }
        else if (Kind == SkinKind)
        {
            float3 painted = Diffuse.Sample(Smooth, i.uv).rgb;
            colour *= painted * painted * lerp(1, Skin.rgb, normal.b);
            gloss = 0.05;
        }
        else if (Kind == EyeKind)
        {
            float3 painted = Diffuse.Sample(Smooth, i.uv).rgb;
            colour = painted * painted * lerp(1, Iris.rgb, mask.r);
            gloss = 0.5;
            folds = 0.5;
        }
        else
        {
            solid = normal.a;
            colour = Kind == Lashes ? Hair.rgb * 0.08 : lerp(Hair.rgb, Strands.rgb, normal.b) * lerp(0.55, 1, mask.a);
            gloss = Kind == Lashes ? 0 : 0.12;
        }

        clip(solid - (Kind == Sheer ? 0.02 : Kind == SheerSolid ? Whole : 0.35));
        if (Kind == Sheer)
            clip(Whole - solid);
    }

    float3 eye = normalize(Eye.xyz - i.at), n = normalize(facing);
    if (dot(n, eye) < 0)
        n = -n;
    if (Kind != Plain)
        n = Folded(n, i.at, i.uv, folds);

    // A large soft lamp from the upper left of whoever looks, a weaker one from the right, and the room all round.
    float3 back = normalize(float3(Eye.x - i.at.x, 0, Eye.z - i.at.z)), side = float3(back.z, 0, -back.x);
    float3 key = normalize(back * 0.9 - side * 0.55 + float3(0, 0.7, 0)), fill = normalize(back * 0.6 + side * 0.9 + float3(0, 0.15, 0));
    float lamp = saturate((dot(n, key) + 0.5) / 1.5), other = saturate((dot(n, fill) + 0.5) / 1.5);
    float3 room = lerp(float3(0.34, 0.31, 0.33), float3(0.50, 0.50, 0.53), 0.5 + 0.5 * n.y);
    float3 light = (room + lamp * lamp * float3(0.80, 0.77, 0.73) + other * other * float3(0.16, 0.17, 0.20)) * open;

    // The light on the floor shines up at whoever stands in it, and an edge keeps dark clothes apart from a dark window.
    float edge = pow(1 - saturate(dot(n, eye)), 3);
    float glow = saturate(0.5 - 0.5 * n.y) * saturate(1 - (i.at.y - Eye.w) / 0.7) * 0.35;
    float3 seen = Kind == Plain ? colour * light * 1.05
        : colour * (light + Role.rgb * glow) + gloss * pow(saturate(dot(n, normalize(key + eye))), 24) + (0.045 + 0.10 * Role.rgb * Role.rgb) * edge;
    seen = sqrt(saturate(seen / (1 + 0.10 * seen)));

    // Seen from the side there is more of it in the way.
    float there = Kind == Sheer ? saturate(1 - pow(max(1 - solid, 0), 1 / max(abs(dot(normalize(facing), eye)), 0.35))) : 1;
    return float4(lerp(Fade.rgb, seen, Fade.a), there);
}

float4 WholeVS(uint corner : SV_VertexID) : SV_Position
{
    return float4(corner == 1 ? 3 : -1, corner == 2 ? -3 : 1, 0, 1);
}

// From what was drawn to a picture that can lie on anything: the colour of what is there, and how much of it there is.
// A small picture is drawn twice as large each way, so that what is finer than a pixel does not flicker.
float4 WholePS(float4 place : SV_Position) : SV_Target
{
    int times = Times > 1 ? 2 : 1;
    float4 sum = 0;
    [loop] for (int y = 0; y < times; y++)
        [loop] for (int x = 0; x < times; x++)
            [unroll] for (int i = 0; i < 4; i++)
                sum += Drawn.Load(int2(place.xy) * times + int2(x, y), i);
    return float4(sum.rgb / max(sum.a, 0.0001), sum.a / (4 * times * times));
}
