using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class TooltipChecks
{
    internal static void Run(ImGuiIOPtr io)
    {
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        Frame(false);
        Frame(false);
        var baseline = io.MetricsActiveWindows;
        var idle = Frame(true);
        Require(idle.Focused && !idle.Hovered && !io.NavVisible, "implicit focus without navigation");
        Require(io.MetricsActiveWindows == baseline, "idle focus must not open a tooltip");

        var center = (idle.Min + idle.Max) / 2;
        io.AddMousePosEvent(center.X, center.Y);
        Require(Frame(true).Hovered && io.MetricsActiveWindows == baseline + 1, "pointer tooltip");
        Frame(true, disabled: true);
        Require(io.MetricsActiveWindows == baseline + 1, "disabled pointer tooltip");
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        Frame(true);
        Require(io.MetricsActiveWindows == baseline, "pointer left the button");

        io.AddKeyEvent(ImGuiKey.Tab, true);
        Frame(true);
        io.AddKeyEvent(ImGuiKey.Tab, false);
        var tab = Frame(true);
        Require(tab.Focused && io.NavVisible && io.MetricsActiveWindows == baseline + 1, "keyboard tooltip");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Frame(true);
            Require(io.MetricsActiveWindows == baseline + 1, "visible tooltip");
            Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "tooltip allocation");
        }
        Console.WriteLine($"Idle, pointer, disabled and keyboard hints passed. {AllocationCheck.Samples} visible tooltips allocated 0 managed bytes.");
    }

    private static ButtonResponse Frame(bool hint, bool disabled = false)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowFocus();
            using var window = Ui.Window("Hints").FillViewport().Borderless().Draw();
            var row = window.Row().Draw();
            var button = row.Button("Save").Disabled(disabled);
            if (hint) button.Tooltip("Save preferences");
            row.Dispose();
            return button.Response;
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
