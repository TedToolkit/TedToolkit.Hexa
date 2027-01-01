using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Motion;
using TedToolkit.Hexa.UI.RichText;

internal static class CompositionChecks
{
    private static readonly int[] TrackWeights = [1, 1];
    private const int LargeCount = 257;

    internal static void Run(ImGuiIOPtr io)
    {
        LayoutStorage.Release();
        var first = Frame(io, LargeCount);
        var second = Frame(io, LargeCount);
        Require(second.Height == first.Height, "repeatable first-frame height");
        Require(second.Bytes == 0, "lists reused immediately");
        Console.WriteLine($"First large layout allocated {first.Bytes} bytes and the next allocated {second.Bytes}.");

        LayoutStorage.Release();
        const int extraItems = 3; // First button, nested stack and last button.
        LayoutStorage.Reserve(containers: 6, itemsPerContainer: LargeCount + extraItems);
        Require(Frame(io, LargeCount).Bytes == 0, "reserved list capacity");
        var shortFrame = Frame(io, 1);
        Require(shortFrame.Height < first.Height, "hidden items removed on next frame");
        for (var i = 0; i < AllocationCheck.Samples; i++)
            Require(Frame(io, i % 2 == 0 ? LargeCount : 1).Bytes == 0, "alternating layout allocation");
        Console.WriteLine($"Nested layouts alternating 1 and {LargeCount} labels, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        io.AddMousePosEvent(first.Target.X, first.Target.Y);
        Frame(io, 1);
        io.AddMouseButtonEvent(0, true);
        Frame(io, LargeCount);
        io.AddMouseButtonEvent(0, false);
        Require(Frame(io, 1).Clicked, "nested top button receives click");
        Require(!Frame(io, LargeCount).Clicked, "nested click not replayed");
        CheckLifetime();
        CheckMotion(io);
        CheckText(io);
        LayoutStorage.Release();
    }

    private static (float Height, long Bytes, Vector2 Target, bool Clicked) Frame(ImGuiIOPtr io, int count)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(io.DisplaySize);
            using var window = ImGuiRaii.Window("Automatic layout");
            Require(window.Succeed, "automatic layout window");

            var before = GC.GetAllocatedBytesForCurrentThread();
            var grid = Ui.Current.Grid().Weights(TrackWeights);
            var tags = grid.Wrap().Key(1);
            var first = tags.Button("First");
            var stack = tags.Stack().Key(2);
            var back = stack.Button("Background");
            var badge = stack.Wrap().Key(3).Anchor(Anchor.TopRight);
            var top = badge.Button("X");
            var settings = grid.Column().Key(4);
            settings.Text("Settings");
            var option = settings.CheckBox("Sync", true);
            for (var i = 0; i < count; i++)
                tags.Text("Item");
            first = first.Tooltip("Retained across list growth");
            var last = tags.Button("Last");
            var height = grid.Submit(600).Y;
            Require(top.Max.X == back.Max.X && top.Min.Y == back.Min.Y, "nested top-right anchor");
            Require(!option.Changed && option.Value, "deferred checkbox state");
            Require(first.Min.X <= last.Min.X && first.Min.Y <= last.Min.Y, "handle survived reallocation");

            var row = Ui.Current.Row();
            var editor = row.Edit(Ui.Current.TextInput("##retained"), "value");
            for (var i = 0; i < count; i++)
                row.Spacer();
            row.Submit();
            Require(editor.Value == "value", "editor survived reallocation");
            Require(!back.Clicked(), "nested layer blocks background");
            return (height, GC.GetAllocatedBytesForCurrentThread() - before, (top.Min + top.Max) / 2, top.Clicked());
        }
        finally
        {
            ImGui.EndFrame();
        }
    }

    private static void CheckLifetime()
    {
        ImGui.NewFrame();
        var root = Ui.Current.Stack();
        var child = root.Wrap();
        var nested = child.Grid().Weights(stackalloc int[] { 1, 2 });
        var button = nested.Button("Old");
        var right = nested.Button("Right");
        try { child.Submit(); throw new Exception("child drew separately"); }
        catch (InvalidOperationException) { }
        try { _ = button.Min; throw new Exception("early response"); }
        catch (InvalidOperationException) { }
        root.Submit();
        Require(right.Min.X >= button.Max.X, "grid inside wrap inside stack");
        var current = ImGui.GetCurrentContext();
        var other = ImGui.CreateContext();
        try
        {
            ImGui.SetCurrentContext(other);
            try { _ = button.Clicked(); throw new Exception("result from a different context"); }
            catch (InvalidOperationException) { }
            ImGui.SetCurrentContext(default(ImGuiContextPtr));
            try { _ = button.Clicked(); throw new Exception("result without a current context"); }
            catch (InvalidOperationException) { }
        }
        finally
        {
            ImGui.SetCurrentContext(current);
            ImGui.DestroyContext(other);
        }
        Require(right.Min.X >= button.Max.X, "original context restored");
        try { child.Text("late"); throw new Exception("late addition"); }
        catch (InvalidOperationException) { }
        ImGui.EndFrame();
        ImGui.NewFrame();
        // Validate before another layout has had a chance to recycle the slot.
        try { _ = button.Clicked(); throw new Exception("stale frame before rent"); }
        catch (InvalidOperationException) { }
        var replacement = Ui.Current.Stack();
        replacement.Wrap().Button("New");
        replacement.Submit();
        try { _ = button.Clicked(); throw new Exception("expired response"); }
        catch (InvalidOperationException) { }
        ImGui.EndFrame();
    }

    private static void CheckMotion(ImGuiIOPtr io)
    {
        var duration = TimeSpan.FromSeconds(io.DeltaTime * 4);
        var value = new AnimatedFloat(0);
        ImGui.NewFrame();
        Require(value.MoveTo(1, duration) == 0, "start animation");
        ImGui.EndFrame();
        ImGui.NewFrame();
        var current = value.Value;
        Require(current > 0 && current < 1 && value.MoveTo(0, duration) == current, "continuous retarget");
        Require(value.MoveTo(1, TimeSpan.Zero) == 1 && !value.Running, "reduced motion");
        var fade = new Transition();
        fade.Start(duration, Easing.EaseInOut, duration, reverse: true);
        Require(fade.Progress == 1 && fade.Running, "delay and reverse");
        fade.Finish();
        Require(fade.Progress == 0 && !fade.Running, "reverse completion");
        ImGui.EndFrame();
    }

    private static void CheckText(ImGuiIOPtr io)
    {
        var paragraph = new RichTextBlock(new TextRun("Open", Decoration: Decoration.Link),
            new TextRun("  中文自动换行测试"), new TextRun(" draft", Decoration: Decoration.Strike));
        for (var frame = 0; frame < 6; frame++)
        {
            if (frame == 2) io.AddMouseButtonEvent(0, true);
            if (frame == 3) io.AddMouseButtonEvent(0, false);
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Rich text");
                Require(window.Succeed, "rich text window");
                var origin = ImGui.GetCursorScreenPos();
                var ui = Ui.Current;
                var block = ui.Column();
                block.Add(1, paragraph);
                var narrow = ImGui.CalcTextSize("Open").X;
                var needed = paragraph.Measure(narrow);
                Require(needed.Y > paragraph.Measure(io.DisplaySize.X).Y, "CJK reflow");
                block.Submit();
                if (frame == 0)
                    io.AddMousePosEvent(origin.X + narrow / 2, origin.Y + ImGui.GetTextLineHeight() / 2);
                Require(paragraph.ClickedRun == (frame == 3 ? 0 : null), "native link activation");
            }
            finally { ImGui.EndFrame(); }
        }
        Console.WriteLine("Stale handles, animation retargeting, CJK reflow and link input passed.");
    }

    private static void Require(bool success, string message)
    {
        if (!success)
            throw new InvalidOperationException(message);
    }
}
