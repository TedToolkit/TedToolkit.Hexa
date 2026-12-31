using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

internal static class ScopeChecks
{
    private sealed class Counter : Component
    {
        internal int Measures, Draws;
        public override Vector2 Measure(float width)
        {
            Measures++;
            return new Vector2(ImGui.GetFrameHeight());
        }
        public override void Draw(Vector2 size)
        {
            Draws++;
            ImGui.Dummy(size);
        }
    }

    internal static void Run(ImGuiIOPtr io)
    {
        var enabled = false;
        var second = false;
        var nickname = "";
        var volume = 0;
        var checks = 0;
        var saves = 0;
        var pins = 0;
        var tagClicks = 0;
        var count = new Counter();
        Vector2 check = default, save = default, pin = default, tag = default, input = default, slider = default;
        long Frame()
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Scoped controls");
                var ui = new Ui();
                var origin = ImGui.GetCursorScreenPos();
                var width = ImGui.GetContentRegionAvail().X;
                var height = ImGui.GetFrameHeight();
                check = origin + new Vector2(height / 2);
                var previous = count.Draws;
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var row = ui.Row())
                {
                    var wasEnabled = enabled;
                    var changed = row.CheckBox("Network", ref enabled);
                    Require(changed == (enabled != wasEnabled), "write through on the same line");
                    if (changed) checks++;
                    row.Text(enabled ? "Online" : "Offline");
                    row.Spacer();
                    var button = row.Button("Save").Disabled(!enabled);
                    if (button.Clicked())
                        saves++;
                    var response = button.Response();
                    Require(response.Max.X == origin.X + width && response.Min.Y == origin.Y, "right aligned after early read");
                    save = (response.Min + response.Max) / 2;
                }
                RowButton last;
                using (var grid = ui.GridColumns(2))
                {
                    using (var cell = grid.Cell())
                    {
                        cell.Add(count);
                        using var row = cell.Row();
                        row.CheckBox("Network", ref second);
                        row.Spacer();
                        var action = row.Button("Apply").Response();
                        Require(action.Max.X <= origin.X + width / 2, "nested spacer stays in its column");
                    }
                    using (var wrap = grid.Wrap())
                    {
                        var first = wrap.Button("First").Response();
                        var next = wrap.Button("Next");
                        if (next.Clicked()) tagClicks++;
                        var secondTag = next.Response();
                        Require(secondTag.Min.X > first.Max.X, "sibling after early result");
                        tag = (secondTag.Min + secondTag.Max) / 2;
                        last = wrap.Button("Last");
                    }
                }
                Require(last.Min.X > tag.X, "dispose submits pending tail");
                Require(count.Draws == previous + 1 && count.Measures == count.Draws, "once per component");
                RowButton back, front;
                using (var stack = ui.Stack())
                {
                    back = stack.Button("Details", minWidth: width);
                    front = stack.Button("Pin", anchor: Anchor.Right);
                }
                if (front.Clicked()) pins++;
                Require(!back.Clicked() && front.Max.X == back.Max.X, "stack owns hit");
                pin = (front.Min + front.Max) / 2;

                var labels = ImGui.GetTextLineHeightWithSpacing();
                var editorY = ImGui.GetCursorScreenPos().Y + labels + height / 2;
                var column = (width - ImGui.GetStyle().ItemSpacing.X) / 2;
                input = new(origin.X + height, editorY);
                slider = new(origin.X + width - column / 2, editorY);
                using (var form = ui.GridColumns(2))
                {
                    form.TextInput("Name").Placeholder("Name").Changed(ref nickname);
                    form.Slider("Volume").Range(0, 100).Step(5).Changed(ref volume);
                }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }

        void Click(Vector2 point)
        {
            io.AddMousePosEvent(point.X, point.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
        }

        Frame();
        Click(save);
        Require(saves == 0, "disabled action");
        Click(check);
        Require(checks == 1 && enabled && !second, "same-label toggles stay independent");
        Click(save);
        Click(tag);
        Click(pin);
        Click(slider);
        Require(volume == 50, "numeric ref updated");
        Click(input);
        io.AddInputCharactersUTF8("中文");
        Frame();
        Require(nickname == "中文", "text ref updated");
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame();
            if (i >= 0 && bytes != 0) throw new Exception($"Scoped UI allocated {bytes} bytes.");
        }
        Require(checks == 1 && saves == 1 && pins == 1 && tagClicks == 1, "no repeated actions");
        Guards();
        Console.WriteLine($"Scoped controls, same-line edits and native actions passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void Guards()
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
            using var window = ImGuiRaii.Window("Scope guards");
            var ui = new Ui();
            var origin = ImGui.GetCursorScreenPos();
            using (var row = ui.Row())
            {
                row.Button("Cancelled");
                row.Cancel();
            }
            Require(origin == ImGui.GetCursorScreenPos(), "cancel before submission");
            var grid = ui.GridColumns(1);
            var cell = grid.Cell();
            var child = cell.Button("Child");
            cell.Dispose();
            Require(origin == ImGui.GetCursorScreenPos(), "child only closes declarations");
            try { cell.Text("Too late"); throw new Exception("late child declaration"); }
            catch (InvalidOperationException) { }
            grid.Dispose();
            var end = ImGui.GetCursorScreenPos();
            grid.Dispose();
            Require(end == ImGui.GetCursorScreenPos() && child.Min == origin, "idempotent root");
            using (var stack = ui.Stack())
            {
                var top = stack.Button("Final");
                _ = top.Clicked();
                try { stack.Text("Late"); throw new Exception("late layer"); }
                catch (InvalidOperationException) { }
            }
            using (var row = ui.Row())
            {
                var first = row.Button("Read");
                _ = first.Clicked();
                try { first.Disabled(); throw new Exception("mutation after read"); }
                catch (InvalidOperationException) { }
                row.Button("Tail");
            }
            using (var root = ui.Vertical())
            {
                RowButton earlier;
                using (var actions = root.Row())
                    earlier = actions.Button("Earlier");
                var first = earlier.Response();
                using var row = root.Row();
                row.Spacer();
                var last = row.Button("Last").Response();
                Require(last.Min.Y >= first.Max.Y, "read a closed child before starting another");
            }
            using (var row = ui.Row())
            {
                row.Spacer();
                var first = row.Button("Right").Response();
                var next = row.Button("More").Response();
                Require(next.Min.Y >= first.Max.Y, "new line after consuming the spacer");
            }
            using (var grid2 = ui.GridColumns(2))
            {
                using var wrap = grid2.Wrap();
                var first = wrap.Button("Anchor").Response();
                var next = wrap.Button("Other").Response();
                Require(next.Min.X > first.Max.X, "growth within an open child");
                wrap.Button("Unrequested tail");
            }
            var beforeException = ImGui.GetCursorScreenPos();
            try
            {
                using var row = ui.Row();
                try
                {
                    row.Button("Cancelled on error");
                    throw new ArgumentException();
                }
                catch
                {
                    row.Cancel();
                    throw;
                }
            }
            catch (ArgumentException) { }
            Require(ImGui.GetCursorScreenPos() == beforeException, "no pending draw during unwind");
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
