using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

namespace TedToolkit.Hexa.UI.Gallery;

// Revolve a closed (radius, height) profile. Each profile segment has its own
// normal so chamfers and flat faces can share positions without smoothing.
internal static class TurnedPart
{
    internal static Mesh Create(GpuDevice device, int sides, ReadOnlySpan<Vector2> profile, bool textured = false) =>
        Create(device, null, sides, profile, textured: textured);

    internal static Mesh Create(GpuDevice device, Dictionary<Mesh, FaceMap>? faces, int sides,
        ReadOnlySpan<Vector2> profile, bool flat = false, bool textured = false)
    {
        const int verticesPerQuad = 4;
        const int indicesPerQuad = 6;
        var vertices = new Vertex[profile.Length * sides * verticesPerQuad];
        var uv = textured ? new Vector2[vertices.Length] : Array.Empty<Vector2>();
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
                if (textured)
                {
                    const float repeats = 8;
                    float u0 = repeats * i / sides, u1 = repeats * (i + 1) / sides;
                    float v0 = (float)edge / profile.Length, v1 = (float)(edge + 1) / profile.Length;
                    uv[vertex] = new(u0, v0);
                    uv[vertex + 1] = new(u0, v1);
                    uv[vertex + 2] = new(u1, v1);
                    uv[vertex + 3] = new(u1, v0);
                }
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
        var mesh = device.CreateMesh(vertices, indices, uv);
        // One smooth profile band is one face. A faceted part has one face per sector quad.
        int trianglesPerFace = flat ? 2 : sides * 2;
        faces?.Add(mesh, new FaceMap(mesh, indices.Length / 3 / trianglesPerFace, trianglesPerFace));
        return mesh;

        Vector3 Direction(int sector)
        {
            var angle = MathF.Tau * (sector % sides) / sides;
            return new(MathF.Cos(angle), 0, MathF.Sin(angle));
        }
    }
}
