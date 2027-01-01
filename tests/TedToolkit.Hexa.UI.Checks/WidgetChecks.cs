using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Motion;

internal static class WidgetChecks
{
    internal static void Run(ImGuiIOPtr io)
    {
        var toast = new Toast("##toast");
        var fade = new Transition();
        var duration = TimeSpan.FromSeconds(io.DeltaTime * 2);
        for (var frame = 0; frame < 4; frame++)
        {
            ImGui.NewFrame();
            try
            {
                using var window = ImGuiRaii.Window("Dialogs");
                Require(window.Succeed, "show dialogs");
                var ui = new Ui();
                if (frame == 0)
                {
                    toast.Show("Saved", duration);
                    fade.Start(duration);
                    ui.OpenPopup("Options");
                }
                using (var popup = ui.Popup("Options"))
                {
                    Require(popup.Succeed == (frame == 0), "popup close");
                    if (popup)
                    {
                        using (var menu = ui.Menu("Tools"))
                        {
                            if (menu)
                                ui.MenuItem("Save");
                        }
                        ui.ClosePopup();
                    }
                }
                if (frame == 1)
                    ui.OpenPopup("Confirm");
                using (var modal = ui.Dialog("Confirm"))
                {
                    Require(modal.Succeed == (frame == 1), "modal close");
                    if (modal)
                        ui.ClosePopup();
                }
                var alpha = ImGui.GetStyle().Alpha;
                using (fade.FadeIn())
                    Require(ImGui.GetStyle().Alpha == alpha * fade.Progress, "transition progress");
                Require(ImGui.GetStyle().Alpha == alpha, "restore page alpha");
                Require(toast.Draw() == fade.Running, "toast lifetime");
            }
            finally
            {
                ImGui.EndFrame();
            }
        }
        Require(!fade.Running && fade.Progress == 1, "transition completes");
        CheckCalendar(io, DateOnly.MinValue);
        CheckCalendar(io, DateOnly.MaxValue);
        Console.WriteLine("Popup, modal, toast, page transition and calendar bounds passed.");
    }

    private static void CheckCalendar(ImGuiIOPtr io, DateOnly date)
    {
        var picker = new DatePicker();
        var value = date;
        for (var frame = 0; frame < 8; frame++)
        {
            if (frame == 2)
                io.AddMouseButtonEvent(0, true);
            if (frame == 3)
                io.AddMouseButtonEvent(0, false);
            if (frame == 6)
                io.AddKeyEvent(ImGuiKey.Escape, true);
            if (frame == 7)
                io.AddKeyEvent(ImGuiKey.Escape, false);

            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Calendar");
                Require(window.Succeed, "calendar window");
                var target = ImGui.GetCursorScreenPos() + new Vector2(ImGui.GetFrameHeight() / 2);
                Require(!picker.Changed("Date", ref value) && value == date, "calendar preserves date");
                if (frame == 0)
                    io.AddMousePosEvent(target.X, target.Y);
                if (frame == 5)
                    Require(ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup), "calendar opened");
            }
            finally
            {
                ImGui.EndFrame();
            }
        }
    }

    private static void Require(bool result, string message)
    {
        if (!result)
            throw new InvalidOperationException(message);
    }
}
