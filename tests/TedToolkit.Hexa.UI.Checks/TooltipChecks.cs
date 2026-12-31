using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class TooltipChecks
{
    private static bool _clicked, _right;
    private readonly record struct Sample(Vector2 Min, Vector2 Max, bool Clicked, bool RightClicked);

    internal static void Run(ImGuiIOPtr io)
    {
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        Frame(false);
        Frame(false);
        var baseline = io.MetricsActiveWindows;
        var idle = Frame(true);
        Require(!io.NavVisible, "implicit focus without navigation");
        Require(io.MetricsActiveWindows == baseline, "idle focus must not open a tooltip");

        var center = (idle.Min + idle.Max) / 2;
        io.AddMousePosEvent(center.X, center.Y);
        Frame(true);
        Require(io.MetricsActiveWindows == baseline + 1, "pointer tooltip");
        Frame(true, disabled: true);
        Require(io.MetricsActiveWindows == baseline + 1, "disabled pointer tooltip");
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        Frame(true);
        Require(io.MetricsActiveWindows == baseline, "pointer left the button");

        io.AddKeyEvent(ImGuiKey.Tab, true);
        Frame(true);
        io.AddKeyEvent(ImGuiKey.Tab, false);
        Frame(true);
        Require(io.NavVisible && io.MetricsActiveWindows == baseline + 1, "keyboard tooltip");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Frame(true);
            Require(io.MetricsActiveWindows == baseline + 1, "visible tooltip");
            Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "tooltip allocation");
        }
        CheckImmediate(io, baseline);
        Console.WriteLine($"Idle, pointer, disabled and keyboard hints passed. {AllocationCheck.Samples} visible tooltips allocated 0 managed bytes.");
    }

    private static void CheckImmediate(ImGuiIOPtr io, int baseline)
    {
        var first = Draw(capture: true);
        var center = (first.Min + first.Max) / 2;
        io.AddMousePosEvent(center.X, center.Y);
        Draw(hint: true);
        Require(io.MetricsActiveWindows == baseline + 1, "immediate Draw tooltip");
        Draw(hint: true, disabled: true);
        Require(io.MetricsActiveWindows == baseline + 1, "disabled immediate tooltip");

        io.AddMouseButtonEvent(1, true);
        var response = Draw(capture: true);
        Require(response.RightClicked && !response.Clicked, "independent secondary action");
        io.AddMouseButtonEvent(1, false);
        Draw();
        io.AddMouseButtonEvent(0, true);
        Require(!Draw().Clicked, "immediate press");
        io.AddMouseButtonEvent(0, false);
        Require(Draw().Clicked && !Draw().Clicked, "one immediate click");
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);

        static Sample Draw(bool capture = false, bool hint = false, bool disabled = false)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Hints", WindowOptions.Default.FillViewport().Borderless());
                var button = window.Button("Open").Disabled(disabled);
                _clicked = _right = false;
                if (capture) button.OnClick(static () => _clicked = true, static () => _right = true);
                else if (hint) button.Tooltip("Open settings").Draw();
                else _clicked = button.Clicked();
                return new(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), _clicked, _right);
            }
            finally { ImGui.EndFrame(); }
        }
    }

    private static Sample Frame(bool hint, bool disabled = false)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowFocus();
            using var window = Ui.Window("Hints", WindowOptions.Default.FillViewport().Borderless());
            var row = window.Row();
            var button = row.Button("Save").Disabled(disabled);
            if (hint) button.Tooltip("Save preferences");
            row.Dispose();
            return new(button.Min, button.Max, button.Clicked, false);
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
