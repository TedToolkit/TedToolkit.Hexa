using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;

internal static class AssemblyEditorChecks
{
    internal static void Run(ImGuiIOPtr io)
    {
        var scene = new Scene();
        var selection = new SceneSelection(scene);
        var group = scene.Group();
        var a = group.Group();
        var b = group.Group();
        var editor = new AssemblyEditor(selection,
            [new(group, "Root", 0), new(a, "Bolt", 1), new(b, "Bolt", 1)]);
        editor.Tree.SetExpanded(0, false);
        selection.Select(b);
        editor.Sync();
        Require(editor.ActiveKey == 2 && editor.Tree.IsExpanded(0), "reveal viewport hit");
        editor.Activate(1, SelectionMode.Add);
        Require(selection.Primary == a && editor.Marked.SetEquals([1, 2]), "add by tree key");
        editor.Activate(1, SelectionMode.Toggle);
        Require(selection.Primary == b && editor.ActiveKey == 2, "toggle primary");
        foreach (var degrees in new[] { new Vector3(30, -50, 18), new Vector3(90, 10, 20), new Vector3(-90, 10, 20) })
        {
            var rotation = AssemblyEditor.Rotation(degrees);
            var roundtrip = AssemblyEditor.Rotation(AssemblyEditor.Degrees(rotation));
            Require(Math.Abs(Quaternion.Dot(rotation, roundtrip)) > 0.99999f, "orientation round trip");
        }
        b.Position = Vector3.One;
        b.Rotation = AssemblyEditor.Rotation(new(30, 40, 50));
        var pose = b.Transform;
        void Frame(bool narrow, bool measure = false)
        {
            io.DisplaySize = narrow ? new(480, 400) : new(900, 600);
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Linked").FillViewport().Borderless().Draw();
                float share = 0.4f;
                var panes = window.Split("panels").Border().Draw(ref share);
                long before = GC.GetAllocatedBytesForCurrentThread();
                using (var tree = panes.First()) editor.DrawTree(tree);
                using (var properties = panes.Second()) editor.DrawProperties(properties);
                if (measure) Require(GC.GetAllocatedBytesForCurrentThread() == before, "linked panel allocations");
            }
            finally { ImGui.EndFrame(); }
        }
        io.AddMousePosEvent(-100, -100);
        for (int i = 0; i < 128; i++) Frame((i & 1) == 0);
        for (int i = 0; i < 1024; i++) Frame((i & 1) == 0, true);
        Require(b.Transform == pose && a.Transform == Transform.Identity, "external pose preserved");
        editor.HidePrimary();
        Require(!b.IsVisible && selection.Count == 0 && editor.ActiveKey == null, "hide clears selection");
        editor.Activate(2, SelectionMode.Replace);
        Require(b.IsVisible && selection.Primary == b, "restore hidden row");
        b.Remove();
        group.Group();
        editor.Refresh();
        editor.Sync();
        Require(!editor.Tree.Contains(2) && editor.ActiveKey == null && selection.Count == 0, "removed row");
        Console.WriteLine("Linked assembly selection, reveal, visibility and 1024 alternating panels at 0 B passed.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
