using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.UI;

internal static class CameraChecks
{
    internal static void Run(object owner, Vertex[] vertices, uint[] indices)
    {
        using var mesh = new TestMesh(owner);
        mesh.Index(vertices, indices);
        var scene = new Scene();
        var parent = scene.Group().Position(2, 3, 4).Rotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.6f));
        var leaf = parent.Add(mesh).Position(1, 0, 2).Scale(new Vector3(2, 1, 4));
        var hidden = parent.Add(mesh).Position(1000, 0, 0);
        hidden.Visible = false;
        var other = scene.Add(mesh).Position(-30, 0, -5);
        foreach (bool ortho in new[] { false, true })
        foreach (var extent in new[] { new Vector2(200, 700), new Vector2(800, 300) })
        {
            float aspect = extent.X / extent.Y;
            var camera = new OrbitCamera { Yaw = 0.75f, Pitch = 0.45f, Orthographic = ortho };
            Require(camera.Fit(scene, aspect, parent), "fit branch");
            var distance = camera.Distance;
            Require(distance < 15 && camera.Fit(scene, aspect, leaf) && camera.Distance == distance, "hidden sibling");
            CheckInside(leaf, camera.Project(aspect));
            var point = camera.Target;
            var delta = new Vector2(25, -30);
            camera.Pan(delta, extent);
            var projected = Ndc(point, camera.Project(aspect));
            Require(Vector2.Distance(new Vector2(projected.X, -projected.Y) * extent / 2, delta) < 0.01f, "screen pan");
            Require(camera.Fit(scene, aspect) && camera.Distance > distance, "fit all");
            CheckInside(leaf, camera.Project(aspect));
            CheckInside(other, camera.Project(aspect));
            var previous = camera;
            Require(!camera.Fit(scene, aspect, hidden) && !camera.Fit(new Scene(), aspect) &&
                !camera.Fit(scene, aspect, new Scene().Group()) && camera.Equals(previous), "empty fit leaves camera alone");
        }
        var test = new OrbitCamera();
        using var pointMesh = new TestMesh(owner);
        pointMesh.Index([new(Vector3.Zero, Vector3.UnitZ)], [0, 0, 0]);
        var single = scene.Add(pointMesh);
        Require(test.Fit(scene, 1, single) && test.Distance > 0 && float.IsFinite(test.Project(1).M11), "point");
        single.Remove();
        Require(!test.Fit(scene, 1, single), "retired");
        try { test.Fit(scene, float.NaN); throw new InvalidOperationException("aspect"); }
        catch (ArgumentOutOfRangeException) { }
        Gestures();
        RepeatFit(owner, mesh);
        Console.WriteLine("Camera framing, hidden subtrees, pan, orbit and click suppression passed.");

        void CheckInside(SceneNode node, Matrix4x4 projection)
        {
            foreach (var vertex in vertices)
            {
                var p = Ndc(vertex.Position, node.WorldMatrix * projection);
                Require(MathF.Abs(p.X) < 1 && MathF.Abs(p.Y) < 1 && p.Z is > 0 and < 1, "inside panel");
            }
        }
    }

    private static void RepeatFit(object owner, Mesh mesh)
    {
        var scene = new Scene();
        var group = scene.Group();
        for (int i = 0; i < 10_000; i++) group.Add(mesh).Position(i % 100, i / 100, 0);
        var camera = new OrbitCamera();
        for (int i = 0; i < 128; i++) camera.Fit(scene, 1, group);
        const int frames = 1024;
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
            Require(camera.Fit(scene, 1 + (i & 1), group), "fit assembly");
        long ticks = Stopwatch.GetTimestamp() - start;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(bytes == 0, "fit allocated");
        Console.WriteLine($"Fit 10,000 parts: {ticks * 1e6 / Stopwatch.Frequency / frames:F3} us/call, {bytes} B managed");

        var center = camera.Target;
        group.Position(10, 0, 0);
        Require(camera.Fit(scene, 1, group) && camera.Target.X == center.X + 10, "group moved");
        group.Visible = false;
        Require(!camera.Fit(scene, 1, group), "group hidden");
        group.Visible = true;
        var extra = group.Add(mesh).Position(300, 0, 0);
        Require(camera.Fit(scene, 1, group) && camera.Target.X > 100, "child added");
        using var point = new TestMesh(owner);
        point.Index([new(new Vector3(100, 0, 0), Vector3.UnitZ)], [0, 0, 0]);
        extra.Mesh = point;
        Require(camera.Fit(scene, 1, group) && camera.Target.X > 200, "mesh replaced");
        point.Dispose();
        Require(camera.Fit(scene, 1, group) && camera.Target.X == center.X + 10, "mesh retired");
        scene.Add(mesh).Position(-300, 0, 0);
        Require(camera.Fit(scene, 1, group) && camera.Target.X > 0, "subtree");
        Require(camera.Fit(scene, 1) && camera.Target.X < 0, "whole scene");
        group.Remove();
        Require(camera.Fit(scene, 1) && camera.Target.X == -300, "subtree removed");
    }

    private static Vector3 Ndc(Vector3 point, Matrix4x4 matrix)
    {
        var p = Vector4.Transform(new Vector4(point, 1), matrix);
        return new Vector3(p.X, p.Y, p.Z) / p.W;
    }

    private static unsafe void Gestures()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new(640, 480);
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.ConfigInputTrickleEventQueue = false;
            io.Fonts.AddFontDefault();
            var camera = new OrbitCamera();
            var input = new ViewportGesture();
            bool Frame()
            {
                ImGui.NewFrame();
                try
                {
                    using var window = Ui.Window("Panel").FillViewport().Borderless().Draw();
                    ImGui.InvisibleButton("mesh", new Vector2(400, 300));
                    return input.Update(ref camera, new Vector2(400, 300));
                }
                finally { ImGui.EndFrame(); }
            }
            io.AddMousePosEvent(100, 100);
            Frame(); Frame();
            io.AddKeyEvent(ImGuiKey.ModShift, true);
            io.AddMouseButtonEvent(0, true); Frame();
            io.AddMousePosEvent(140, 120); Frame();
            io.AddKeyEvent(ImGuiKey.ModShift, false); Frame();
            io.AddMouseButtonEvent(0, false);
            Require(!Frame() && camera.Target != Vector3.Zero && camera.Yaw == 0, "pan");
            io.AddMouseButtonEvent(0, true); Frame();
            io.AddMousePosEvent(100, 100); Frame();
            io.AddMouseButtonEvent(0, false);
            Require(!Frame() && camera.Yaw != 0, "orbit");
            io.AddMouseButtonEvent(0, true); Frame();
            io.AddMouseButtonEvent(0, false);
            Require(Frame() && !Frame(), "click once");
            GizmoChecks.Run(io);
            SelectionChecks.Gestures(io);
            AssemblyEditorChecks.Run(io);
        }
        finally { ImGui.DestroyContext(context); }
    }

    private static void Require(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }
}
