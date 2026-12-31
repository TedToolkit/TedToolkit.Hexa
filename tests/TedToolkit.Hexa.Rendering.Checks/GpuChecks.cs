using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.SDL3;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;
using TedToolkit.Hexa.UI;
using Backend = Hexa.NET.ImGui.Backends.SDL3;

internal static unsafe class GpuChecks
{
    internal static void Run(string driver, Vertex[] vertices, uint[] indices)
    {
        Require(SDL.Init((uint)SDLInitFlags.Video));
        try
        {
            using var device = new GpuDevice(driver: driver);
            using var mesh = device.CreateMesh(vertices, indices);
            Array.Clear(vertices);
            Array.Clear(indices);
            using var panel = device.CreateTarget();
            using var foreign = new TestMesh(device);
            using (var rejected = device.CreateTarget())
            {
                using var scene = rejected.Begin(16, 16, Matrix4x4.Identity, Vector4.Zero);
                var blocked = false;
                try { scene.Mesh(foreign).Draw(); }
                catch (ArgumentException) { blocked = true; }
                Require(blocked);
            }
            var front = Matrix4x4.CreateTranslation(0, 0, -0.25f);
            const int size = 128;
            for (var i = 0; i < 4; i++)
            {
                var extent = i == 3 ? size * 2 : size;
                using (var scene = panel.Begin(extent, extent, Matrix4x4.Identity, Vector4.UnitW))
                {
                    if (i != 2)
                    {
                        scene.Mesh(mesh).Transform(front).Color(Vector4.UnitX).Draw();
                        scene.Mesh(mesh).Color(Vector4.UnitY).Draw();
                    }
                }
                Require(panel.PassCount == (i == 0 ? 1 : i));
                Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
                Pixel(device.Renderer, extent / 2, i != 2);
                Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
            }
            VerifyWindow(device, mesh);
            var expectedBytes = vertices.Length * sizeof(Vertex) + indices.Length * sizeof(uint);
            Require(device.UploadCount == 1 && device.UploadedBytes == expectedBytes);
            Console.WriteLine($"{driver} depth, clear, resize, first-frame image, orbit, zoom, AA and 1024 UI frames passed. 1 upload, 0 B/frame.");
        }
        finally { SDL.Quit(); }
    }

    private static void VerifyWindow(GpuDevice device, Mesh mesh)
    {
        const int size = 256;
        var output = SDL.CreateTexture(device.Renderer, SDLPixelFormat.Rgba32, SDLTextureAccess.Target, size, size);
        Require(!output.IsNull && SDL.SetRenderTarget(device.Renderer, output));
        var context = ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new(size, size);
        Backend.ImGuiImplSDL3.SetCurrentContext(context);
        var renderer = (Backend.SDLRenderer*)device.Renderer.Handle;
        Require(Backend.ImGuiImplSDL3.SDLRenderer3Init(renderer));
        using var panel = new Viewport(device);
        try
        {
            for (var i = -128; i < 1024; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                if (i >= 0) panel.Camera.Yaw = (i & 1) * 0.02f;
                SubmitInputFrame();
                if (i >= 0) Require(GC.GetAllocatedBytesForCurrentThread() == before);
                if (i == -128) Pixel(device.Renderer, size / 2, true);
                if (i == -1) Require(panel.PassCount == 1);
            }
            Require(panel.PassCount == 1024);
            var initial = panel.Camera;
            io.AddMousePosEvent(size / 2, size / 2);
            SubmitInputFrame();
            io.AddMouseButtonEvent(0, true);
            SubmitInputFrame();
            io.AddMousePosEvent(size / 2 + 30, size / 2 + 10);
            SubmitInputFrame();
            Require(panel.Camera.Yaw != initial.Yaw && panel.Camera.Pitch != initial.Pitch);
            io.AddMouseButtonEvent(0, false);
            SubmitInputFrame();
            io.AddMouseWheelEvent(0, 1);
            SubmitInputFrame();
            Require(panel.Camera.Distance < initial.Distance);
            var beforeResize = panel.PassCount;
            SubmitInputFrame(true);
            SubmitInputFrame(true);
            Require(panel.PassCount == beforeResize + 1);
            device.WaitIdle();

            void SubmitInputFrame(bool smooth = false)
            {
                Backend.ImGuiImplSDL3.SDLRenderer3NewFrame();
                ImGui.NewFrame();
                using (var window = Ui.Window("Mesh").FillViewport().Borderless().Draw())
                {
                    using var view = window.Viewport(panel).Supersample(smooth).Draw();
                    view.Mesh(mesh).Color(Vector4.UnitX).Draw();
                }
                ImGui.Render();
                Backend.ImGuiImplSDL3.SDLRenderer3RenderDrawData(ImGui.GetDrawData(), renderer);
            }
        }
        finally
        {
            Backend.ImGuiImplSDL3.SDLRenderer3Shutdown();
            ImGui.DestroyContext(context);
            SDL.DestroyTexture(output);
        }
    }

    private static void Pixel(SDLRendererPtr renderer, int center, bool red)
    {
        var surface = SDL.RenderReadPixels(renderer, default);
        Require(!surface.IsNull);
        try
        {
            byte r, g, b, a;
            Require(SDL.ReadSurfacePixel(surface, center, center, &r, &g, &b, &a));
            if (red ? r <= g || r <= b : r + g + b != 0)
                throw new InvalidOperationException($"Unexpected center pixel {r} {g} {b} {a}.");
        }
        finally { SDL.DestroySurface(surface); }
    }

    private static void Require(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new InvalidOperationException($"{test} failed. {SDL.GetErrorS()}");
    }
}
