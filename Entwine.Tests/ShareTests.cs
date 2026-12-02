using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Setup codes: what goes in comes out, and nothing harmful gets through. </summary>
internal static class ShareTests
{
    public static void Run(T t)
    {
        var setup = CharacterSetup.CreateDefault("Someone");
        setup.Plugs![0].Reach = 2.25f;
        setup.Plugs[0].Bones = "a_bone, b_bone, c_bone";
        setup.Sockets![1].WayIn = WayIn.MinusY;
        setup.Sockets[1].Kind = SocketKind.Ring;
        setup.Sockets[0].Reactions!.Add(new Reaction { Bone = "extra", Scale = new Vector3(1.1f, 1.2f, 1.3f), Offset = new Vector3(0.01f, -0.02f, 0.03f), From = 0.25f, To = 0.75f, Shape = ReactionShape.Bump, FollowGirth = false });
        setup.Sockets[0].Offset = new Vector3(0.012f, -0.02f, 0.035f);
        setup.Hands![0].Offset = new Vector3(-0.005f, 0.015f, 0.02f);

        var code = ShareCode.Encode(setup);
        t.Check($"share: a code is one short line ({code.Length} characters)", code.StartsWith("ENT1:") && !code.Contains('\n') && code.Length < 2000);

        t.Check("share: reads its own code", ShareCode.TryDecode(code, out var back, out var problem));
        t.Check("share: no complaint", problem.Length == 0);
        t.Check("share: plug survives", back.Plugs!.Count == 1 && back.Plugs[0].Reach == 2.25f && back.Plugs[0].Bones == "a_bone, b_bone, c_bone");
        t.Check("share: sockets survive", back.Sockets!.Count == 2 && back.Sockets[1].WayIn == WayIn.MinusY && back.Sockets[1].Kind == SocketKind.Ring);
        var extra = back.Sockets[0].Reactions![1];
        t.Check("share: reaction survives", extra.Bone == "extra" && extra.Scale == new Vector3(1.1f, 1.2f, 1.3f) && extra.Offset == new Vector3(0.01f, -0.02f, 0.03f)
                                            && extra.From == 0.25f && extra.To == 0.75f && extra.Shape == ReactionShape.Bump && !extra.FollowGirth);
        t.Check("share: moved spots survive", back.Sockets[0].Offset == new Vector3(0.012f, -0.02f, 0.035f) && back.Sockets[1].Offset == Vector3.Zero
                                              && back.Hands![0].Offset == new Vector3(-0.005f, 0.015f, 0.02f) && back.Hands[1].Offset == Vector3.Zero);
        t.Check("share: surrounding spaces are fine", ShareCode.TryDecode("  " + code + "\r\n", out _, out _));

        // Versions apart: a code from before spots could be moved, and one from a later version with things in
        // it this one has never heard of. The reader is the same one the released version has.
        t.Check("share: a code without moved spots reads, and nothing is moved",
            ShareCode.TryDecode(Pack("{\"Sockets\":[{\"Bone\":\"s\"}],\"Hands\":[{\"Upper\":\"a\"}]}"), out var plain, out _)
            && plain.Sockets![0].Offset == Vector3.Zero && plain.Hands![0].Offset == Vector3.Zero);
        t.Check("share: settings this version does not know are skipped",
            ShareCode.TryDecode(Pack("{\"Sockets\":[{\"Bone\":\"s\",\"Later\":{\"X\":1},\"FullDepth\":0.5}],\"Newer\":[1,2]}"), out var later, out _)
            && later.Sockets![0].Bone == "s" && later.Sockets[0].FullDepth == 0.5f);
        t.Check("share: a code made under the working name still reads", ShareCode.TryDecode("DVT1:" + code["ENT1:".Length..], out var older, out _) && older.Plugs![0].Reach == 2.25f);

        // Things that are not codes.
        t.Check("share: plain text refused", !ShareCode.TryDecode("hello there", out _, out problem) && problem.Length > 0);
        t.Check("share: empty refused", !ShareCode.TryDecode(null, out _, out _) && !ShareCode.TryDecode("", out _, out _));
        t.Check("share: broken base64 refused", !ShareCode.TryDecode("DVT1:!!!not base64!!!", out _, out _));
        t.Check("share: cut-off code refused", !ShareCode.TryDecode(code[..(code.Length / 2)], out _, out _));
        t.Check("share: random bytes refused", !ShareCode.TryDecode("DVT1:" + Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8, 9]), out _, out _));
        t.Check("share: overlong code refused", !ShareCode.TryDecode("DVT1:" + new string('A', 50_000), out _, out _));

        // A hostile code: valid packing, absurd contents. It must come out tame.
        var hostile = Pack("{\"Name\":\"x\",\"Plugs\":[{\"Bones\":\"a,b\",\"Reach\":1e30,\"MaxBend\":-1,\"Softness\":99}],"
                           + "\"Sockets\":[{\"Bone\":\"s\",\"FullDepth\":-4,\"WayIn\":77,\"Offset\":{\"X\":500,\"Y\":-9,\"Z\":0.05},\"Reactions\":[{\"Bone\":\"s\",\"Scale\":{\"X\":1e9,\"Y\":0,\"Z\":-3},\"Offset\":{\"X\":500,\"Y\":0,\"Z\":0}}]}],"
                           + "\"Hands\":[{\"Upper\":\"a\",\"Offset\":{\"X\":-1e30,\"Y\":0,\"Z\":0.1}}]}");
        t.Check("share: hostile code still reads", ShareCode.TryDecode(hostile, out var tame, out _));
        t.Check("share: its plug is clamped", tame.Plugs![0].Reach == 4f && tame.Plugs[0].MaxBend == 5f && tame.Plugs[0].Softness == 1f);
        t.Check("share: its socket is clamped", tame.Sockets![0].FullDepth == 0.1f && tame.Sockets[0].WayIn == WayIn.Auto);
        var r = tame.Sockets[0].Reactions![0];
        t.Check("share: its reaction is clamped", r.Scale == new Vector3(4f, 0.1f, 0.1f) && r.Offset.X == 0.2f);
        t.Check("share: its moved spots are kept near the bone", tame.Sockets[0].Offset == new Vector3(CharacterSetup.SpotLimit, -CharacterSetup.SpotLimit, 0.05f)
                                                                  && tame.Hands!.Count == 1 && tame.Hands[0].Offset == new Vector3(-CharacterSetup.SpotLimit, 0f, 0.1f));

        // Far too many parts are cut down.
        var many = new StringBuilder("{\"Plugs\":[");
        for (var i = 0; i < 200; i++) many.Append(i == 0 ? "{}" : ",{}");
        many.Append("],\"Sockets\":[");
        for (var i = 0; i < 200; i++) many.Append(i == 0 ? "{}" : ",{}");
        many.Append("]}");
        t.Check("share: crowded code reads", ShareCode.TryDecode(Pack(many.ToString()), out var cut, out _));
        t.Check("share: and is cut to the limits", cut.Plugs!.Count == 4 && cut.Sockets!.Count == 8);

        // A small code that unpacks to a mountain is stopped while unpacking.
        var bomb = Pack("{\"Name\":\"" + new string('a', 3_000_000) + "\"}");
        t.Check($"share: a code that unpacks to megabytes is refused ({bomb.Length} characters in)", bomb.Length < 40_000 && !ShareCode.TryDecode(bomb, out _, out _));

        t.Check("share: null parts in a list are dropped", ShareCode.TryDecode(Pack("{\"Plugs\":[null,{}],\"Sockets\":[null]}"), out var holes, out _) && holes.Plugs!.Count == 1 && holes.Sockets!.Count == 0);
    }

    private static string Pack(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(bytes, 0, bytes.Length);
        return "DVT1:" + Convert.ToBase64String(packed.ToArray());
    }
}
