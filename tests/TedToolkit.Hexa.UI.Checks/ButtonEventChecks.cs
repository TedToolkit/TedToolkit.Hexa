using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class ButtonEventChecks
{
    private const int Wide = 640;
    private const int TitleWrap = 136;
    private const int ButtonWrap = 82;
    private static int _first, _second, _primary;

    internal static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new(1024, 768);
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.Fonts.AddFontDefault();
            foreach (var width in new[] { Wide, TitleWrap, ButtonWrap })
            {
                for (var variant = 0; variant < 8; variant++)
                {
                    bool identical = (variant & 1) != 0, disabled = (variant & 2) != 0;
                    bool sibling = (variant & 4) != 0;
                    var (first, second, gap) = Draw(width, identical, disabled, sibling);
                    foreach (var target in new[] { first, second, gap })
                    {
                        _first = _second = _primary = 0;
                        io.AddMousePosEvent(target.X, target.Y);
                        Draw(width, identical, disabled, sibling);
                        io.AddMouseButtonEvent(1, true);
                        Draw(width, identical, disabled, sibling);
                        var a = target == first && !disabled ? 1 : 0;
                        var b = target == second ? 1 : 0;
                        Require(_first == a && _second == b && _primary == 0, "right press routes by slot");
                        Draw(width, identical, disabled, sibling);
                        io.AddMouseButtonEvent(1, false);
                        Draw(width, identical, disabled, sibling);
                        Require(_first == a && _second == b && _primary == 0, "hold and release do not repeat");
                    }
                }
            }

            CheckSimultaneousEvents(io);
            CheckAsyncRight(io);
            CheckBusySecondary(io);
            var point = Draw(Wide, true, false).Second;
            io.AddMousePosEvent(point.X, point.Y);
            Draw(Wide, true, false);
            io.AddMouseButtonEvent(0, true);
            Draw(Wide, true, false);
            io.AddMouseButtonEvent(0, false);
            Draw(Wide, true, false);
            Require(_primary == 1 && _first == 0 && _second == 0, "primary and secondary are independent");

            for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                io.AddMouseButtonEvent(1, (i & 1) == 0);
                Draw(Wide, true, false, sibling: (i & 2) != 0);
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "event allocation");
                if (i == -1) _second = 0;
            }
            Require(_second == AllocationCheck.Samples / 2 && _first == 0 && _primary == 1, "one handler per press");
            Console.WriteLine($"Button event routing, repeated labels, overflow and copies passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        }
        finally
        {
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
        }
    }

    private static void CheckSimultaneousEvents(ImGuiIOPtr io)
    {
        // A native release and a secondary press can arrive in the same frame.
        // Configure the secondary first, including when the primary uses explicit state.
        var sequence = new List<int>(2);
        Action primary = () => sequence.Add(1);
        Action secondary = () => sequence.Add(2);
        Vector2 Frame(bool explicitState, bool reverse, bool querySibling)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowSize(new(Wide, 320));
                using var window = Ui.Window("Events").Borderless().Draw();
                using var root = window.Column();
                using var row = root.Row();
                row.Text("Settings").Spacer();
                var cancel = row.Button("Cancel");
                var button = row.Button("Both");
                if (reverse) button = button.OnRightClick(secondary);
                button = explicitState
                    ? button.OnClick(sequence, static events => events.Add(1))
                    : button.OnClick(primary);
                if (!reverse) button = button.OnRightClick(secondary);
                if (querySibling)
                    Require(!cancel.Clicked(), "earlier sibling queries its own native result");
                else
                    button.Draw();
                var clicked = button.Clicked();
                Require(button.Clicked() == clicked && cancel.Max.X < button.Min.X, "one result in source order");
                Require(sequence.Count == 0, "defer both events until the root closes");
                return (button.Min + button.Max) / 2;
            }
            finally { ImGui.EndFrame(); }
        }

        var trickle = io.ConfigInputTrickleEventQueue;
        io.ConfigInputTrickleEventQueue = false;
        try
        {
            for (var variant = 0; variant < 8; variant++)
            {
                var state = (variant & 1) != 0;
                var reverse = (variant & 2) != 0;
                var sibling = (variant & 4) != 0;
                var point = Frame(state, reverse, sibling);
                io.AddMousePosEvent(point.X, point.Y);
                Frame(state, reverse, sibling);
                io.AddMouseButtonEvent(0, true);
                Frame(state, reverse, sibling);
                io.AddMouseButtonEvent(0, false);
                io.AddMouseButtonEvent(1, true);
                var before = GC.GetAllocatedBytesForCurrentThread();
                Frame(state, reverse, sibling);
                Require(GC.GetAllocatedBytesForCurrentThread() == before, "first simultaneous activation allocated");
                Require(sequence.Count == 2 && sequence[0] == (reverse ? 2 : 1) &&
                    sequence[1] == (reverse ? 1 : 2), "dispatch in subscription order");
                sequence.Clear();
                io.AddMouseButtonEvent(1, false);
                Frame(state, reverse, sibling);
                Require(sequence.Count == 0, "no event replay");
            }
        }
        finally { io.ConfigInputTrickleEventQueue = trickle; }
    }

    private static void CheckAsyncRight(ImGuiIOPtr io)
    {
        var starts = 0;
        Task Work()
        {
            starts++;
            return Task.CompletedTask;
        }

        var menu = new AsyncAction(Work);
        Vector2 Frame(bool direct)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Events").Borderless().Draw();
                if (direct)
                {
                    window.Button("Menu").OnRightClick(menu).Draw();
                    return (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                }
                using var row = window.Row();
                var button = row.Button("Menu");
                button.OnRightClick(menu).Draw();
                row.Dispose();
                return (button.Min + button.Max) / 2;
            }
            finally { ImGui.EndFrame(); }
        }

        for (var i = 0; i < 2; i++)
        {
            var direct = i == 0;
            var point = Frame(direct);
            io.AddMousePosEvent(point.X, point.Y);
            Frame(direct);
            io.AddMouseButtonEvent(1, true);
            Frame(direct);
            io.AddMouseButtonEvent(1, false);
            Frame(direct);
            Require(starts == i + 1 && menu.Error is null, "secondary command executes once");
        }
    }

    private static void CheckBusySecondary(ImGuiIOPtr io)
    {
        var completion = new TaskCompletionSource();
        var command = new AsyncAction(() => completion.Task);
        var activations = 0;
        Action activate = () => activations++;
        var retained = Ui.Current.Button("Direct").OnRightClick(command).BusyText("Running").OnClick(activate);

        (Vector2 Direct, Vector2 Row) Frame()
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowSize(new(Wide, 320));
                using var window = Ui.Window("Events").Borderless().Draw();
                retained.Draw();
                var direct = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                var width = ImGui.GetItemRectMax().X - ImGui.GetItemRectMin().X;
                using var row = window.Row();
                var button = row.Button("Row");
                button.OnClick(activate).BusyText("Running").OnRightClick(command).Draw();
                row.Dispose();
                if (command.IsRunning)
                    Require(width == button.Max.X - button.Min.X, "secondary action changes both captions");
                return (direct, (button.Min + button.Max) / 2);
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
        Require(command.Execute(), "start secondary action after configuration");
        Click(Frame().Direct);
        Click(Frame().Row);
        Require(activations == 0, "busy secondary action disables both primary handlers");
        completion.SetResult();
        command.Completion.GetAwaiter().GetResult();
        Click(Frame().Direct);
        Click(Frame().Row);
        Require(activations == 2, "retained and measured buttons recover after completion");
    }

    private static (Vector2 First, Vector2 Second, Vector2 Gap) Draw(int width, bool identical, bool disabled, bool sibling = false)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(new(width, 320));
            using var window = Ui.Window("Events").Borderless().Draw();
            using var row = window.Row();
            var copy = row;
            row.Text("Settings").Spacer();
            var first = copy.Button("Cancel").Disabled(disabled);
            var second = row.Button(identical ? "Cancel" : "Save");
            first = first.OnRightClick(static () => _first++).OnClick(static () => _primary++);
            second = second.OnClick(static () => _primary++).OnRightClick(static () => _second++);
            if (sibling)
            {
                _ = first.Clicked();
                _ = second.Clicked();
            }
            else
            {
                first.Draw();
                second.Draw();
            }
            var before = _first + _second + _primary;
            copy.Dispose();
            row.Dispose();
            Require(_first + _second + _primary - before is 0 or 1, "one dispatch across copies");
            var a = (first.Min + first.Max) / 2;
            var b = (second.Min + second.Max) / 2;
            if (width == ButtonWrap)
            {
                Require(second.Min.Y >= first.Max.Y, "second button wraps");
                return (a, b, new(a.X, (first.Max.Y + second.Min.Y) / 2));
            }
            Require(second.Min.X >= first.Max.X && a.Y == b.Y, "preserve declaration order");
            return (a, b, new((first.Max.X + second.Min.X) / 2, a.Y));
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
