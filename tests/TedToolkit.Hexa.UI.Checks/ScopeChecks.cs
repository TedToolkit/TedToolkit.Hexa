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
        var cancels = 0;
        var pins = 0;
        var tagClicks = 0;
        var count = new Counter();
        Vector2 check = default, cancel = default, save = default, pin = default, tag = default, input = default, slider = default;
        long Frame()
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Scoped controls");
                var ui = Ui.Current;
                var origin = ImGui.GetCursorScreenPos();
                var width = ImGui.GetContentRegionAvail().X;
                var height = ImGui.GetFrameHeight();
                check = origin + new Vector2(height / 2);
                var previous = count.Draws;
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var row = ui.Row().Draw())
                {
                    var wasEnabled = enabled;
                    var changed = row.CheckBox("Network", ref enabled);
                    Require(changed == (enabled != wasEnabled), "write through on the same line");
                    if (changed) checks++;
                    row.Text(enabled ? "Online" : "Offline");
                    row.Spacer();
                    var button = row.Button("Save").Disabled(!enabled).CaptureResponse();
                    if (button.Clicked())
                        saves++;
                    var response = button.Response();
                    Require(response.Max.X == origin.X + width && response.Min.Y == origin.Y, "right aligned after early read");
                    save = (response.Min + response.Max) / 2;
                    var other = row.Button("Cancel").Response();
                    if (other.Clicked) cancels++;
                    Require(other.Max.X + ImGui.GetStyle().ItemSpacing.X == response.Min.X &&
                        other.Min.Y == response.Min.Y, "second button consumes spacer on the same line");
                    cancel = (other.Min + other.Max) / 2;
                }
                RowButton last;
                using (var grid = ui.Grid().Columns(2).Draw())
                {
                    using (var cell = grid.Cell())
                    {
                        cell.Add(count);
                        using var row = cell.Row().Draw();
                        row.CheckBox("Network", ref second);
                        row.Spacer();
                        var action = row.Button("Apply").Response();
                        Require(action.Max.X <= origin.X + width / 2, "nested spacer stays in its column");
                    }
                    using (var wrap = grid.Wrap().Draw())
                    {
                        var first = wrap.Button("First").Response();
                        var next = wrap.Button("Next").CaptureResponse();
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
                using (var stack = ui.Stack().Draw())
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
                using (var form = ui.Grid().Columns(2).Draw())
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
        Click(cancel);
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
        Require(checks == 1 && saves == 1 && cancels == 1 && pins == 1 && tagClicks == 1, "no repeated actions");
        Guards();
        CheckActions(io);
        Console.WriteLine($"Scoped controls, same-line edits and native actions passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void CheckActions(ImGuiIOPtr io)
    {
        const string saveLabel = "Save###save";
        const string longerLabel = "Save workspace###save";
        var saves = 0;
        var cancels = 0;
        Vector2 savePoint = default, cancelPoint = default;

        long Frame(bool narrow = false, bool extra = false, bool longer = false, bool interact = false)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Right edge");
                var ui = Ui.Current;
                var label = longer ? longerLabel : saveLabel;
                var gap = ImGui.GetStyle().ItemSpacing.X;
                var padding = ImGui.GetStyle().FramePadding.X;
                var buttonWidth = MathF.Ceiling(ImGui.CalcTextSize(label, true).X + 2 * padding);
                var titleWidth = ImGui.CalcTextSize("Settings").X;
                var start = ImGui.GetCursorScreenPos();
                // Leave exactly enough space for the title, the spacer and the first action.
                if (narrow)
                    ImGui.SetCursorScreenPos(start with { X = start.X + ImGui.GetContentRegionAvail().X - titleWidth - 2 * gap - buttonWidth });
                var origin = ImGui.GetCursorScreenPos();
                var right = origin.X + ImGui.GetContentRegionAvail().X;
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var row = ui.Row().Draw())
                {
                    row.Text("Settings");
                    row.Spacer();
                    if (interact)
                    {
                        if (row.Button(label).Clicked()) saves++;
                        if (row.Button("Cancel").Clicked()) cancels++;
                    }
                    else
                    {
                        var save = row.Button(label).Response();
                        var cancel = row.Button("Cancel").Response();
                        Require(save.Max.X == right && save.Min.Y == origin.Y, "first action anchored on cold and resized frames");
                        Require(narrow
                            ? cancel.Max.X == right && cancel.Min.Y >= save.Max.Y
                            : cancel.Max.X + gap == save.Min.X && cancel.Min.Y == save.Min.Y,
                            "place against right edge without moving a previous action");
                        savePoint = (save.Min + save.Max) / 2;
                        cancelPoint = (cancel.Min + cancel.Max) / 2;
                        if (extra)
                        {
                            var other = row.Button("Help").Response();
                            var fits = cancel.Min.X - gap - (other.Max.X - other.Min.X) >= origin.X;
                            Require(fits
                                ? other.Max.X + gap == cancel.Min.X && other.Min.Y == cancel.Min.Y
                                : other.Max.X == right && other.Min.Y >= cancel.Max.Y, "optional third action");
                        }
                    }
                }

                using (var row = ui.Row().Draw())
                {
                    row.Spacer();
                    var cancel = row.Button("Cancel");
                    var save = row.Button("Save").CaptureResponse();
                    Require(cancel.Response().Max.X + gap == save.Response().Min.X && save.Max.X == right,
                        "a declared pair preserves source order within the scope");
                }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }

        void Click(Vector2 point)
        {
            io.AddMousePosEvent(point.X, point.Y);
            Frame(interact: true);
            io.AddMouseButtonEvent(0, true);
            Frame(interact: true);
            io.AddMouseButtonEvent(0, false);
            Frame(interact: true);
            Frame(interact: true);
        }

        Frame();
        Click(savePoint);
        Click(cancelPoint);
        Require(saves == 1 && cancels == 1, "inline right actions run once");
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame(narrow: i % 3 == 0, extra: (i & 1) == 0, longer: (i & 2) == 0);
            if (i >= 0 && bytes != 0) throw new Exception($"Right actions allocated {bytes} bytes.");
        }
        Console.WriteLine($"Inline actions, edge placement, overflow and dynamic labels passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void Guards()
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
            using var window = ImGuiRaii.Window("Scope guards");
            var ui = Ui.Current;
            var origin = ImGui.GetCursorScreenPos();
            using (var row = ui.Row().Draw())
            {
                row.Button("Cancelled");
                row.Cancel();
            }
            Require(origin == ImGui.GetCursorScreenPos(), "cancel before submission");
            var grid = ui.Grid().Columns(1).Draw();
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
            using (var stack = ui.Stack().Draw())
            {
                var top = stack.Button("Final");
                _ = top.Clicked();
                try { stack.Text("Late"); throw new Exception("late layer"); }
                catch (InvalidOperationException) { }
            }
            using (var row = ui.Row().Draw())
            {
                var first = row.Button("Read");
                var clicked = first.Clicked();
                Require(first.Clicked == clicked && first.Max.X > first.Min.X, "click-only result keeps layout bounds");
                try { _ = first.Response(); throw new Exception("late full response"); }
                catch (InvalidOperationException) { }
                try { first.Disabled(); throw new Exception("mutation after read"); }
                catch (InvalidOperationException) { }
                row.Button("Tail");
            }
            RowButton retained, ordinary;
            using (var row = ui.Row().Draw())
            {
                retained = row.Button("First").CaptureResponse();
                retained.OnClick(static () => { });
                ordinary = row.Button("Second");
                ordinary.OnClick(static () => { });
            }
            var snapshot = retained.Response;
            Require(snapshot.Min == retained.Min && snapshot.Max == retained.Max &&
                snapshot.Clicked == retained.Clicked, "snapshot and layout agree");
            try { _ = ordinary.Response; throw new Exception("unrequested callback response"); }
            catch (InvalidOperationException) { }
            using (var row = ui.Row().Draw())
            {
                const int extraSnapshots = 64;
                for (var i = 0; i < extraSnapshots; i++)
                    row.Button("More").CaptureResponse();
            }
            Require(retained.Response() == snapshot, "response survives sibling submission and buffer growth");
            using (var root = ui.Column().Draw())
            {
                RowButton earlier;
                using (var actions = root.Row().Draw())
                    earlier = actions.Button("Earlier");
                var first = earlier.Response();
                using var row = root.Row().Draw();
                row.Spacer();
                var last = row.Button("Last").Response();
                Require(last.Min.Y >= first.Max.Y, "read a closed child before starting another");
            }
            using (var row = ui.Row().Draw())
            {
                row.Spacer();
                var first = row.Button("Right").Response();
                var next = row.Button("More").Response();
                Require(next.Min.Y == first.Min.Y && next.Max.X < first.Min.X, "rightmost action stays fixed");
            }
            using (var grid2 = ui.Grid().Columns(2).Draw())
            {
                using var wrap = grid2.Wrap().Draw();
                var first = wrap.Button("Anchor").Response();
                var next = wrap.Button("Other").Response();
                Require(next.Min.X > first.Max.X, "growth within an open child");
                wrap.Button("Unrequested tail");
            }
            var beforeException = ImGui.GetCursorScreenPos();
            try
            {
                using var row = ui.Row().Draw();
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
