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
                for (var variant = 0; variant < 4; variant++)
                {
                    bool identical = (variant & 1) != 0, disabled = (variant & 2) != 0;
                    var (first, second, gap) = Draw(width, identical, disabled);
                    foreach (var target in new[] { first, second, gap })
                    {
                        _first = _second = _primary = 0;
                        io.AddMousePosEvent(target.X, target.Y);
                        Draw(width, identical, disabled);
                        io.AddMouseButtonEvent(1, true);
                        Draw(width, identical, disabled);
                        var a = target == first && !disabled ? 1 : 0;
                        var b = target == second ? 1 : 0;
                        Require(_first == a && _second == b && _primary == 0, "right press routes by slot");
                        Draw(width, identical, disabled);
                        io.AddMouseButtonEvent(1, false);
                        Draw(width, identical, disabled);
                        Require(_first == a && _second == b && _primary == 0, "hold and release do not repeat");
                    }
                }
            }

            CheckAsyncRight(io);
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
                Draw(Wide, true, false);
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
                using var window = Ui.Window("Events", WindowOptions.Default.Borderless());
                if (direct)
                {
                    window.Button("Menu").OnRightClick(menu);
                    return (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                }
                using var row = window.Row();
                var button = row.Button("Menu").OnRightClick(menu);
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

    private static (Vector2 First, Vector2 Second, Vector2 Gap) Draw(int width, bool identical, bool disabled)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(new(width, 320));
            using var window = Ui.Window("Events", WindowOptions.Default.Borderless());
            using var row = window.Row();
            var copy = row;
            row.Text("Settings").Spacer();
            var first = copy.Button("Cancel").Disabled(disabled);
            var second = row.Button(identical ? "Cancel" : "Save");
            first.OnRightClick(static () => _first++).OnClick(static () => _primary++);
            second.OnClick(static () => _primary++, onRightClick: static () => _second++);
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
