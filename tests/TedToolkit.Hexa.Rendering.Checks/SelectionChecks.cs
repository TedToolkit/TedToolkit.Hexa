using System.Diagnostics;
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
        Measure(mesh);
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

    private static void Measure(Mesh mesh)
    {
        var scene = new Scene(10_000);
        for (int y = 0; y < 100; y++)
        for (int x = 0; x < 100; x++)
            scene.Add(mesh).Scale(new Vector3(0.006f)).Position(x * 0.02f - 0.99f, y * 0.02f - 0.99f, 0.2f);
        var selection = new SceneSelection(scene);
        var matrix = Matrix4x4.Identity;
        void Small(int i)
        {
            float offset = (i & 1) * 0.2f;
            selection.Rectangle(matrix, new Vector2(0.45f + offset), new Vector2(0.55f + offset));
            Require(selection.Count == 100, "small rectangle");
        }
        void Toggle(int i)
        {
            selection.Rectangle(matrix, Vector2.Zero, Vector2.One, SelectionMode.Toggle);
            Require(selection.Count == ((i & 1) == 0 ? 0 : 10_000), "full toggle");
        }
        void Validate(int i)
        {
            selection.Prune();
            Require(selection.Count == 10_000, "stable selection");
        }
        Time("100 hits", 64, 256, Small);
        selection.Rectangle(matrix, Vector2.Zero, Vector2.One);
        Time("validate all", 128, 1024, Validate);
        Time("toggle all", 4, 16, Toggle);

        var first = selection[0];
        var last = selection[9999];
        var corner = new Vector2(0.02f, 1);
        selection.Rectangle(matrix, new Vector2(0, 0.98f), corner);
        Require(selection.Count == 4 && selection[0] == first, "spatial order");
        var second = selection[1];
        first.Picking = PickMode.Ignore;
        selection.Prune();
        Require(selection.Count == 3 && selection[0] == second, "invalidated pick mode");
        first.Picking = PickMode.Select;
        first.Reparent(scene.Group());
        selection.Rectangle(matrix, new Vector2(0, 0.98f), corner);
        Require(selection.Primary == first && selection[0] == second, "sparse reparent order");
        first.Position = last.Position;
        selection.Rectangle(matrix, new Vector2(0, 0.98f), corner);
        Require(selection.Count == 3 && !selection.Contains(first), "sparse refit");
        selection.Rectangle(matrix, new Vector2(0, 0.8f), new Vector2(0.2f, 1), SelectionMode.Toggle);
        Require(selection.Count == 396 && !selection.Contains(second), "dense fallback applies once");
        static void Time(string name, int warm, int count, Action<int> run)
        {
            for (int i = 0; i < warm; i++) run(i);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < count; i++) run(i);
            long ticks = Stopwatch.GetTimestamp() - start;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(bytes == 0, "selection allocated");
            Console.WriteLine($"Selection 10k ({name}): {ticks * 1e6 / Stopwatch.Frequency / count:F3} us/op, {bytes} B managed");
        }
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
