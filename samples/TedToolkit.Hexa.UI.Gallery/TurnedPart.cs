using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

namespace TedToolkit.Hexa.UI.Gallery;

// Revolve a closed (radius, height) profile. Each profile segment has its own
// normal so chamfers and flat faces can share positions without smoothing.
internal static class TurnedPart
{
    internal static Mesh Create(GpuDevice device, int sides, ReadOnlySpan<Vector2> profile, bool flat = false)
    {
        const int verticesPerQuad = 4;
        const int indicesPerQuad = 6;
        var vertices = new Vertex[profile.Length * sides * verticesPerQuad];
        var indices = new uint[profile.Length * sides * indicesPerQuad];
        var vertex = 0;
        var index = 0;
        for (var edge = 0; edge < profile.Length; edge++)
        {
            var a = profile[edge];
            var b = profile[(edge + 1) % profile.Length];
            var normal = Vector2.Normalize(new Vector2(b.Y - a.Y, a.X - b.X));
            for (var i = 0; i < sides; i++)
            {
                var left = Direction(i);
                var right = Direction(i + 1);
                var start = (uint)vertex;
                var nl = flat ? Vector3.Normalize(left + right) : left;
                var nr = flat ? nl : right;
                vertices[vertex++] = At(a, left, nl);
                vertices[vertex++] = At(b, left, nl);
                vertices[vertex++] = At(b, right, nr);
                vertices[vertex++] = At(a, right, nr);
                indices[index++] = start;
                indices[index++] = start + 1;
                indices[index++] = start + 2;
                indices[index++] = start;
                indices[index++] = start + 2;
                indices[index++] = start + 3;
            }
            Vertex At(Vector2 point, Vector3 radial, Vector3 face) =>
                new(radial * point.X + Vector3.UnitY * point.Y, face * normal.X + Vector3.UnitY * normal.Y);
        }
        return device.CreateMesh(vertices, indices);

        Vector3 Direction(int sector)
        {
            var angle = MathF.Tau * (sector % sides) / sides;
            return new(MathF.Cos(angle), 0, MathF.Sin(angle));
        }
    }
}
