using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Builds a model from vertices, each with its bones and weights, every vertex used by a triangle. </summary>
internal sealed class ModelMaker
{
    public readonly List<string> Bones = new();
    public readonly List<Vector3> At = new();
    public readonly List<(int Bone, int Weight)[]> Carried = new();

    public int Bone(string name)
    {
        var index = Bones.IndexOf(name);
        if (index < 0)
        {
            Bones.Add(name);
            index = Bones.Count - 1;
        }

        return index;
    }

    public void Add(Vector3 at, params (string Bone, int Weight)[] carried)
    {
        At.Add(at);
        Carried.Add(carried.Select(c => (Bone(c.Bone), c.Weight)).ToArray());
    }

    public MdlGeometry Make()
    {
        var mesh = new MdlGeometry.Mesh { Positions = At.ToArray(), Influences = 4, BoneOf = new ushort[At.Count * 4], Weights = new byte[At.Count * 4] };
        Array.Fill(mesh.BoneOf, MdlGeometry.NoBone);
        for (var v = 0; v < At.Count; v++)
        {
            for (var k = 0; k < Carried[v].Length && k < 4; k++)
            {
                mesh.BoneOf[v * 4 + k] = (ushort)Carried[v][k].Bone;
                mesh.Weights[v * 4 + k] = (byte)Carried[v][k].Weight;
            }
        }

        var indices = new List<ushort>();
        for (var v = 0; v < At.Count; v++)
            indices.AddRange([(ushort)v, (ushort)((v + 1) % At.Count), (ushort)((v + 2) % At.Count)]);
        mesh.Indices = indices.ToArray();
        return new MdlGeometry { Version = MdlGeometry.Version6, Bones = Bones.ToArray(), Meshes = [mesh] };
    }
}
