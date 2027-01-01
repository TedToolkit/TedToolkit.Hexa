using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class SplitChecks
{
    internal static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.ConfigInputTrickleEventQueue = false;
            io.Fonts.AddFontDefault();
            Check(io, false);
            Check(io, true);
        }
        finally { ImGui.DestroyContext(context); }
        Console.WriteLine($"Split drag, constraints, nesting and resize passed. {AllocationCheck.Samples} warmed frames per axis allocated 0 managed bytes.");
    }

    private static void Check(ImGuiIOPtr io, bool stacked)
    {
        float share = 0.4f, nestedShare = 0.5f;
        var axis = stacked ? Vector2.UnitY : Vector2.UnitX;
        Vector2 grip = default, innerGrip = default;
        float firstLength = 0, secondLength = 0;

        void Frame(int length = 640, bool measure = false)
        {
            io.DisplaySize = stacked ? new(400, length) : new(length, 400);
            ImGui.NewFrame();
            try
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                using var window = Ui.Window("Panes").FillViewport().Borderless().Draw();
                var parent = ImGui.GetID("probe");
                var corner = ImGui.GetCursorScreenPos() + window.Available;
                var panes = window.Split("split").MinSizes(100, 150).Stacked(stacked).Draw(ref share);
                Vector2 end;
                uint firstId;
                using (var first = panes.First())
                {
                    firstId = ImGui.GetID("probe");
                    end = ImGui.GetWindowPos() + ImGui.GetWindowSize();
                    firstLength = Vector2.Dot(ImGui.GetWindowSize(), axis);
                    var inner = first.Split("split").Stacked(!stacked).Draw(ref nestedShare);
                    Vector2 a;
                    using (var top = inner.First())
                    {
                        Require(ImGui.GetID("probe") != firstId, "nested identity");
                        a = ImGui.GetWindowPos() + ImGui.GetWindowSize();
                    }
                    using var bottom = inner.Second();
                    innerGrip = (a + ImGui.GetWindowPos()) / 2;
                }
                using (var second = panes.Second())
                {
                    Require(firstId != ImGui.GetID("probe"), "distinct children");
                    grip = (end + ImGui.GetWindowPos()) / 2;
                    secondLength = Vector2.Dot(ImGui.GetWindowSize(), axis);
                    Require(Vector2.Dot(ImGui.GetWindowPos() - end, axis) > 0, "positive divider gap");
                    Require(Vector2.Distance(ImGui.GetWindowPos() + ImGui.GetWindowSize(), corner) < 2,
                        "both axes fit the parent");
                }
                Require(ImGui.GetID("probe") == parent, "restore parent");
                if (measure) Require(GC.GetAllocatedBytesForCurrentThread() == before, "split allocation");
            }
            finally { ImGui.EndFrame(); }
        }

        Frame();
        Frame();
        var initial = firstLength;
        // Press near the edge of the hit area, outside the thin visible separator.
        var press = grip - axis * 2;
        io.AddMousePosEvent(press.X, press.Y);
        Frame();
        io.AddMouseButtonEvent(0, true);
        Frame();
        var destination = press + axis * 60;
        io.AddMousePosEvent(destination.X, destination.Y);
        Frame();
        Require(firstLength == initial + 60 && share > 0.4f && nestedShare == 0.5f, "same-frame outer drag");
        destination = grip + axis * 800;
        io.AddMousePosEvent(destination.X, destination.Y);
        Frame();
        Require(secondLength == 150, "second minimum");
        destination = grip - axis * 800;
        io.AddMousePosEvent(destination.X, destination.Y);
        Frame();
        Require(firstLength == 100, "first minimum");
        io.AddMouseButtonEvent(0, false);
        Frame();
        var preferred = share;
        io.AddMousePosEvent(innerGrip.X, innerGrip.Y);
        Frame();
        io.AddMouseButtonEvent(0, true);
        Frame();
        destination = innerGrip + (Vector2.One - axis) * 40;
        io.AddMousePosEvent(destination.X, destination.Y);
        Frame();
        Require(nestedShare > 0.5f && share == preferred, "nested drag isolated");
        io.AddMouseButtonEvent(0, false);
        Frame();
        Frame(158);
        Require(firstLength > 0 && secondLength > 0 && firstLength < 100 && secondLength < 150, "compressed minima");
        Frame();
        Require(share == preferred && firstLength == 100, "recover after shrinking");

        ImGui.NewFrame();
        try
        {
            var open = false;
            using (var closed = Ui.Window("Closed").Draw(ref open))
            {
                var split = closed.Split("hidden").Draw(ref share);
                using (var a = split.First()) Require(!a.Visible, "hidden first");
                using (var b = split.Second()) Require(!b.Visible, "hidden second");
            }
            using var window = Ui.Window("Panes").FillViewport().Borderless().Draw();
            using var tiny = window.Child().Size(8, 8).Draw();
            var small = tiny.Split("tiny").Stacked(stacked).Draw(ref share);
            using (var a = small.First()) Require(!a.Visible, "no room for first pane");
            using (var b = small.Second()) Require(!b.Visible, "no room for second pane");
        }
        finally { ImGui.EndFrame(); }

        for (int i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            Frame(640 + i % 2, measure: i >= 0);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
