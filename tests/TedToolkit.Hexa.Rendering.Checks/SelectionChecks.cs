using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.UI;

internal static class SelectionChecks
{
    internal static void Run(object owner, Vertex[] vertices, uint[] indices)
    {
        using var mesh = new TestMesh(owner);
        mesh.Index(vertices, indices);
        var scene = new Scene();
        var selection = new SceneSelection(scene);
        var parent = scene.Group().Position(-0.5f, 0, 0);
        var a = parent.Add(mesh).Scale(new Vector3(0.2f));
        var b = scene.Add(mesh).Position(0.5f, 0, 0).Scale(new Vector3(0.2f));
        var behind = scene.Add(mesh).Position(-0.5f, 0, 0.5f).Scale(new Vector3(0.2f));
        scene.Add(mesh).Position(0, 0, -4);
        scene.Add(mesh).Position(0, 0, 4);
        var ignored = scene.Add(mesh);
        ignored.Picking = PickMode.Ignore;
        var blocker = scene.Add(mesh);
        blocker.Picking = PickMode.Occlude;
        var left = new Vector2(0.45f, 1);
        selection.Rectangle(Matrix4x4.Identity, left, Vector2.Zero);
        Require(selection.Count == 2 && selection.Contains(a) && selection.Contains(behind), "crossing and occlusion");
        Require(selection.TryGetRectangle(0, Matrix4x4.Identity, out var min, out var max) &&
            min.X < 0.25f && max.X > 0.25f, "secondary bounds");
        selection.Select(b, SelectionMode.Add);
        selection.Select(b, SelectionMode.Add);
        Require(selection.Count == 3 && selection.Primary == b, "unique primary");
        selection.Rectangle(Matrix4x4.Identity, Vector2.Zero, left, SelectionMode.Toggle);
        Require(selection.Count == 1 && selection.Primary == b, "toggle rectangle");
        selection.Select(null, SelectionMode.Add);
        Require(selection.Contains(b), "modified miss");
        selection.Select(null);
        Require(selection.Count == 0, "clear");
        var camera = new OrbitCamera();
        selection.Rectangle(camera.Project(1), Vector2.Zero, Vector2.One);
        Require(selection.Contains(a) && selection.Contains(b) && selection.Contains(behind), "perspective");
        selection.Select(a);
        selection.Select(b, SelectionMode.Add);
        Require(camera.FitSelection(selection, 1) && MathF.Abs(camera.Target.X) < 0.001f, "union fit");
        parent.Visible = false;
        selection.Prune();
        Require(selection.Primary == b && selection.Count == 1, "hidden ancestor");
        b.Remove();
        var replacement = scene.Add(mesh);
        selection.Prune();
        Require(selection.Count == 0 && !selection.Contains(replacement), "slot reuse");
        selection.Select(replacement);
        mesh.Dispose();
        selection.Prune();
        Require(selection.Count == 0, "mesh retired");
        Console.WriteLine("Rectangle depth, editing membership, union fit and lifetime passed.");
    }

    internal static void Gestures(ImGuiIOPtr io)
    {
        var selection = new SceneSelection(new Scene());
        var node = selection.Scene.Group();
        selection.Select(node);
        var box = new ViewportMarquee();
        var size = new Vector2(400, 300);
        bool Frame()
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Panel").FillViewport().Borderless().Draw();
                ImGui.InvisibleButton("mesh", size);
                var origin = ImGui.GetItemRectMin();
                bool captured = box.Update(selection, Matrix4x4.Identity, origin, size);
                box.Draw(selection, Matrix4x4.Identity, origin, size);
                return captured;
            }
            finally { ImGui.EndFrame(); }
        }
        void Drag()
        {
            io.AddMousePosEvent(100, 100);
            Frame();
            io.AddKeyEvent(ImGuiKey.ModAlt, true);
            io.AddMouseButtonEvent(0, true);
            Require(Frame(), "start marquee");
            io.AddKeyEvent(ImGuiKey.ModAlt, false);
            io.AddMousePosEvent(300, 200);
            Require(Frame() && selection.Count == 1, "preview");
        }
        Drag();
        io.AddKeyEvent(ImGuiKey.Escape, true);
        Frame();
        io.AddKeyEvent(ImGuiKey.Escape, false);
        io.AddMouseButtonEvent(0, false);
        Require(!Frame() && selection.Count == 1, "cancel");
        Drag();
        io.AddMouseButtonEvent(0, false);
        Require(Frame() && selection.Count == 0, "commit once");
        Require(!Frame(), "release capture");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
