using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

internal static class FluentChecks
{
    private static readonly (int Value, string Text)[] Choices = [(1, "One"), (2, "Two")];

    internal static void Run(ImGuiIOPtr io)
    {
        var first = Render("");
        var inputCenter = (first.Start + new Vector2(first.Button.Min.X, first.Button.Max.Y)) / 2;
        io.AddMousePosEvent(inputCenter.X, inputCenter.Y);
        Render("");
        io.AddMouseButtonEvent(0, true);
        Render("");
        io.AddMouseButtonEvent(0, false);
        Require(Render("").Editor.Active, "search focus");
        io.AddInputCharactersUTF8("中文");
        var edited = Render("").Editor;
        Require(edited.Changed && edited.Value == "中文" && !edited.Submitted, "UTF-8 edit");

        io.AddKeyEvent(ImGuiKey.Enter, true);
        Require(Render(edited.Value).Editor.Submitted, "Enter on search");
        io.AddKeyEvent(ImGuiKey.Enter, false);
        Require(!Render(edited.Value).Editor.Submitted, "single submit");

        var go = first.Button;
        var center = (go.Min + go.Max) / 2;
        io.AddMousePosEvent(center.X, center.Y);
        Render(edited.Value);
        io.AddMouseButtonEvent(0, true);
        Render(edited.Value);
        io.AddMouseButtonEvent(0, false);
        Require(Render(edited.Value).Button.Clicked, "trailing search activation");
        Require(!Render(edited.Value).Button.Clicked, "no replay");
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);

        for (var i = 0; i < AllocationCheck.Warmup; i++)
            Render(edited.Value);
        long bytes = 0;
        for (var i = 0; i < AllocationCheck.Samples; i++)
            bytes += Render(edited.Value).Bytes;
        Console.WriteLine($"{AllocationCheck.Samples} warmed frames with search, settings and clipped rows allocated {bytes} managed bytes.");
        Require(bytes == 0, "fluent allocation budget");
        CheckDataLast(io);
        CheckChaining(io);
    }

    private static void CheckChaining(ImGuiIOPtr io)
    {
        var enabled = true;
        var count = 2;
        var text = "Sample";
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            ImGui.NewFrame();
            try
            {
                var ui = Ui.Current;
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Fluent siblings");
                var before = GC.GetAllocatedBytesForCurrentThread();
                ui.Separator("Settings")
                    .CheckBox("Enabled").Draw(ref enabled)
                    .Select("Choice", Choices).Draw(ref count)
                    .Slider("Count").Range(1, 10).Draw(ref count)
                    .TextInput("Name").ReadOnly().Draw(ref text)
                    .Button("Submit").Primary().Disabled().Draw()
                    .Text("End");
                using (var grid = ui.Native.Grid().Columns(2).Draw())
                {
                    Require(grid.Succeed, "visible table");
                    grid.Cell().Button("First").Draw().Text("In the first cell");
                    Require(ImGui.TableGetColumnIndex() == 0, "Draw stays in its cell");
                    grid.Cell().Text("Second");
                    Require(ImGui.TableGetColumnIndex() == 1, "only Cell advances the grid");
                }
                using (var row = ui.Native.Row().Draw())
                {
                    var start = ImGui.GetCursorScreenPos();
                    row.Cell().Button("Left").Draw().Text("Detail");
                    row.Cell().Button("Right").Draw();
                    var next = ImGui.GetItemRectMin();
                    Require(next.X > start.X && next.Y == start.Y, "only Cell advances the row");
                }
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Require(i < 0 || allocated == 0, "chained controls allocated");
                Require(enabled && count == 2 && text == "Sample", "unchanged values");
            }
            finally { ImGui.EndFrame(); }
        }
        Console.WriteLine($"Fluent Draw and native cells passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void CheckDataLast(ImGuiIOPtr io)
    {
        var enabled = false;
        var level = 0;
        const float sliderWidth = 200;
        const float targetFraction = 0.7f;
        var first = Settings(ref enabled, ref level, sliderWidth);
        io.AddMousePosEvent(first.Check.X + first.HalfHeight, first.Check.Y + first.HalfHeight);
        Settings(ref enabled, ref level, sliderWidth);
        io.AddMouseButtonEvent(0, true);
        Settings(ref enabled, ref level, sliderWidth);
        io.AddMouseButtonEvent(0, false);
        Settings(ref enabled, ref level, sliderWidth);
        Require(enabled, "checkbox property write-back");

        io.AddMousePosEvent(first.Slider.X + sliderWidth * targetFraction, first.Slider.Y + first.HalfHeight);
        Settings(ref enabled, ref level, sliderWidth);
        io.AddMouseButtonEvent(0, true);
        Settings(ref enabled, ref level, sliderWidth);
        io.AddMouseButtonEvent(0, false);
        Settings(ref enabled, ref level, sliderWidth);
        Require(level == 70 && enabled, "snapped ref edit");
        Console.WriteLine("Checkbox write-back and stepped slider passed.");
    }

    private static (Vector2 Check, Vector2 Slider, float HalfHeight) Settings(ref bool enabled, ref int level, float sliderWidth)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowPos(new Vector2(16, 16));
            ImGui.SetNextWindowSize(new Vector2(500, 300));
            using var window = ImGuiRaii.Window("Settings");
            Require(window.Succeed, "settings window");
            var ui = Ui.Current;
            var old = ImGui.GetStyle().ItemSpacing;
            Vector2 check;
            Vector2 slider;
            using (ui.Native.Column().Gap(7).Draw())
            {
                check = ImGui.GetCursorScreenPos();
                if (ui.CheckBox("Enable").Changed(enabled, out var next))
                    enabled = next;
                slider = ImGui.GetCursorScreenPos();
                ImGui.SetNextItemWidth(sliderWidth);
                ui.Slider("Level").Range(0, 100).Step(10).Draw(ref level);
            }
            Require(old == ImGui.GetStyle().ItemSpacing, "column restores style");
            return (check, slider, ImGui.GetFrameHeight() / 2);
        }
        finally
        {
            ImGui.EndFrame();
        }
    }

    private static (Vector2 Start, TextResponse Editor, ButtonResponse Button, long Bytes) Render(string keyword)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowPos(new Vector2(10, 10));
            ImGui.SetNextWindowSize(new Vector2(620, 640));
            using var window = ImGuiRaii.Window("Fluent checks");
            Require(window.Succeed, "visible window");

            var start = ImGui.GetCursorScreenPos();
            var right = start.X + ImGui.GetContentRegionAvail().X;
            var original = ImGui.GetStyle().Colors[(int)ImGuiCol.Button];
            var foreground = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            var before = GC.GetAllocatedBytesForCurrentThread();
            var ui = Ui.Current;
            var row = ui.Row().Draw();
            var editor = row.Edit(ui.TextInput("##query").Placeholder("Search"), keyword);
            var go = row.Button("Go").Primary().Tooltip("Search").CaptureResponse();
            row.Submit();
            Require(go.Max.X == right && go.Min.Y == start.Y, "input fits on first frame");
            var text = editor.Response;
            if (!text.Changed)
                Require(ReferenceEquals(text.Value, keyword), "reuse unchanged text");

            ui.Muted("Settings");
            var actions = ui.Row().Draw();
            actions.Muted("100% local");
            actions.Spacer();
            actions.Button("Cancel").Ghost();
            actions.Button("Delete").Danger();
            actions.Submit();
            var activation = ui.Button("Remove").Danger().Disabled().Response();
            Require(!activation.Clicked, "disabled immediate action");
            Require(ImGui.GetStyle().Colors[(int)ImGuiCol.Text] == foreground, "restore text color");
            Require(ImGui.GetStyle().Colors[(int)ImGuiCol.Button] == original, "restore button colors");

            var enabled = true;
            ui.CheckBox("Enabled").Draw(ref enabled);
            Require(enabled, "untouched checkbox");
            var n = 3;
            ui.Slider("Count").Range(1, 10).Draw(ref n);
            var opacity = 0.55f;
            ui.Slider("Opacity").Range(0f, 1f).Step(0.1f).Draw(ref opacity);
            Require(opacity == 0.55f, "no quantization without input");
            Require(!ui.Slider("Scale").Range(0d, 2d).Changed(1d, out var scale) && scale == 1, "double");
            Require(!ui.Select("Theme", Choices).Changed(2, out var theme) && theme == 2, "selection");
            Require(!ui.TextInput("User").ReadOnly().Changed("Ted", out var name) && name == "Ted", "text");
            ui.TextArea("##draft").Response("unchanged");

            using (var child = ImGuiRaii.Child("Results", new Vector2(0, 115)))
            {
                Require(child.Succeed, "visible child");
                var rendered = 0;
                foreach (var index in ui.VisibleRows(10000, ImGui.GetTextLineHeightWithSpacing()))
                {
                    using var key = ui.Key(index);
                    ui.Text("Row");
                    rendered++;
                }
                Require(rendered is > 0 and < 100, "list clipping");
            }

            return (start, text, go.Response, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            ImGui.EndFrame();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
