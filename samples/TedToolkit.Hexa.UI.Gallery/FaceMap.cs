using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

namespace TedToolkit.Hexa.UI.Gallery;

// The lathe emits contiguous, equal-sized faces. Keep this producer-specific convention
// out of the renderer. A producer that reorders triangles must update its own mapping.
internal sealed class FaceMap(Mesh mesh, int faces, int trianglesPerFace)
{
    private readonly Mesh?[] _ranges = new Mesh?[faces];
    private readonly string?[] _labels = new string?[faces];

    internal string Label(int face) => _labels[face] ??= $"Source face  {face}";

    internal int Face(int triangle)
    {
        if (triangle < 0 || triangle / trianglesPerFace >= _ranges.Length)
            throw new ArgumentOutOfRangeException(nameof(triangle));
        return triangle / trianglesPerFace;
    }

    internal Mesh Highlight(GpuDevice device, int face) =>
        _ranges[face] ??= device.CreateHighlight(mesh, face * trianglesPerFace, trianglesPerFace);
}

internal readonly record struct FaceSelection(SceneNode Node, Mesh Source, int Face)
{
    internal bool Current => Node.IsAlive && Node.IsVisible && Node.Mesh == Source && !Source.IsDisposed;

    internal static FaceSelection? From(PickHit? hit, Dictionary<Mesh, FaceMap> faces)
    {
        if (hit is not { } pick || !pick.Node.IsAlive || !pick.Node.IsVisible ||
            pick.Node.Mesh is not { IsDisposed: false } mesh || !faces.TryGetValue(mesh, out var map)) return null;
        return new FaceSelection(pick.Node, mesh, map.Face(pick.Triangle));
    }

    internal void Draw(RenderFrame view, GpuDevice device, Dictionary<Mesh, FaceMap> faces)
    {
        if (!Current) return;
        var range = faces[Source].Highlight(device, Face);
        view.Mesh(range).Transform(Node.WorldMatrix).Color(new Vector4(1, 0.38f, 0.035f, 1)).Draw();
    }
}
