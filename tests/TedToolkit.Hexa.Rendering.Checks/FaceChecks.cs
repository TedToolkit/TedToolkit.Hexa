using System.Numerics;
using Hexa.NET.SDL3;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;
using TedToolkit.Hexa.UI.Gallery;

internal static class FaceChecks
{
    // Two stacked quads, each spanning two triangles. The top face starts at index six.
    private static readonly Vertex[] Vertices =
    [
        new(new(-0.4f, -0.8f, 0.5f), Vector3.UnitZ), new(new(0.4f, -0.8f, 0.5f), Vector3.UnitZ),
        new(new(-0.4f, 0, 0.5f), Vector3.UnitZ), new(new(0.4f, 0, 0.5f), Vector3.UnitZ),
        new(new(-0.4f, 0.8f, 0.5f), Vector3.UnitZ), new(new(0.4f, 0.8f, 0.5f), Vector3.UnitZ)
    ];
    private static readonly uint[] Indices = [0, 1, 3, 0, 3, 2, 2, 3, 5, 2, 5, 4];

    internal static void Run(object owner)
    {
        using var mesh = new TestMesh(owner);
        mesh.Index(Vertices, Indices);
        var faces = new Dictionary<Mesh, FaceMap> { [mesh] = new(mesh, 2, 2) };
        var scene = new Scene();
        var a = scene.Add(mesh);
        var b = scene.Add(mesh).Position(2, 0, 0);
        FaceSelection? Hit(float x, float y) => FaceSelection.From(scene.Pick(new(x, y, 1), -Vector3.UnitZ), faces);
        var face = Hit(0.2f, 0.2f);
        Require(face == new FaceSelection(a, mesh, 1) && Hit(-0.2f, 0.6f) == face, "both triangles");
        Require(Hit(0, -0.2f)?.Face == 0 && Hit(2, 0.3f)?.Node == b && Hit(4, 0) is null, "identity and miss");
        var shield = scene.Add(mesh).Position(0, 0, 0.25f);
        shield.Picking = PickMode.Occlude;
        Require(Hit(0, 0.3f) is null, "occlusion");
        shield.Visible = false;
        a.Visible = false;
        Require(Hit(0, 0.3f) is null && face is { Current: false }, "hidden");
        a.Visible = true;
        using var replacement = new TestMesh(owner);
        a.Mesh = replacement;
        Require(face is { Current: false }, "mesh revision");
        a.Remove();
        Require(face is { Current: false }, "removed");
        Console.WriteLine("Original face mapping, shared instances, hiding, occlusion and replacement passed.");
    }

    internal static unsafe void Gpu(GpuDevice device)
    {
        using var mesh = device.CreateMesh(Vertices, Indices);
        using var target = device.CreateTarget();
        var faces = new Dictionary<Mesh, FaceMap> { [mesh] = new(mesh, 2, 2) };
        var scene = new Scene();
        var blue = Material.Simple(new Vector4(0, 0, 1, 1));
        var a = scene.Add(mesh).Position(-0.5f, 0, 0).Material(blue);
        var b = scene.Add(mesh).Position(0.5f, 0, 0).Material(blue);
        var front = scene.Add(mesh).Position(-0.5f, 0, -0.2f).Material(blue);
        front.Visible = false;
        long uploads = device.UploadCount;
        var selected = new FaceSelection(a, mesh, 1);
        Draw(null, false);
        Draw(selected, true);
        Draw(selected with { Node = b }, false);
        Draw(selected with { Face = 0 }, false);
        front.Visible = true;
        Draw(selected, false);
        Draw(null, false);
        Require(device.UploadCount == uploads, "no geometry upload");
        var range = faces[mesh].Highlight(device, 1);
        var borrowed = new Mesh[4096];
        for (int i = 0; i < borrowed.Length; i++) borrowed[i] = device.CreateHighlight(mesh, 0, 1);
        borrowed[17].Dispose();
        Require(!mesh.IsDisposed && !range.IsDisposed && !borrowed[18].IsDisposed, "independent disposal");
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        mesh.Dispose();
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        Console.WriteLine($"Retire mesh with 4096 extra ranges: {elapsed.TotalMicroseconds:F1} us");
        Require(borrowed.All(item => item.IsDisposed), "all borrowed ranges retired");
        Require(range.IsDisposed && !selected.Current, "derived range retired");
        Console.WriteLine("GPU face range, sibling isolation, occlusion and mesh retirement passed.");

        void Draw(FaceSelection? selection, bool red)
        {
            using (var view = target.Begin(128, 128, Matrix4x4.Identity, Vector4.UnitW))
            {
                view.Draw(scene);
                selection?.Draw(view, device, faces);
            }
            Require(SDL.SetRenderTarget(device.Renderer, target.Texture), "target");
            var image = SDL.RenderReadPixels(device.Renderer, default);
            Require(!image.IsNull, "readback");
            try
            {
                Check(20, 24, red);
                Check(44, 48, red);
                Check(96, 32, selection?.Node == b);
                Check(32, 96, selection?.Face == 0);
            }
            finally
            {
                SDL.DestroySurface(image);
                SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr));
            }
            void Check(int x, int y, bool highlight)
            {
                byte r, g, blueChannel, alpha;
                Require(SDL.ReadSurfacePixel(image, x, y, &r, &g, &blueChannel, &alpha), "pixel");
                if (highlight ? r <= blueChannel : r >= blueChannel)
                    throw new InvalidOperationException($"Face at {x},{y} expected highlight {highlight}, got {r},{g},{blueChannel}");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
