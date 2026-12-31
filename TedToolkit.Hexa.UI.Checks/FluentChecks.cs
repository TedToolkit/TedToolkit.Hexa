using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

internal static class FluentChecks
{
    private static readonly (int Value, string Text)[] Choices = [(1, "One"), (2, "Two")];

    internal static void Run(ImGuiIOPtr io)
    {
        var first = Render("");
        io.AddMousePosEvent(first.Start.X + 16, first.Start.Y + 8);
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
        io.AddMousePosEvent(970, 720);

        for (var i = 0; i < 128; i++)
            Render(edited.Value);
        long bytes = 0;
        for (var i = 0; i < 1024; i++)
            bytes += Render(edited.Value).Bytes;
        Console.WriteLine($"1024 warmed frames with search, settings and clipped rows allocated {bytes} managed bytes.");
        Require(bytes == 0, "fluent allocation budget");
        CheckDataLast(io);
    }

    private static void CheckDataLast(ImGuiIOPtr io)
    {
        var enabled = false;
        var level = 0;
        var first = Settings(ref enabled, ref level);
        io.AddMousePosEvent(first.Check.X + 5, first.Check.Y + 5);
        Settings(ref enabled, ref level);
        io.AddMouseButtonEvent(0, true);
        Settings(ref enabled, ref level);
        io.AddMouseButtonEvent(0, false);
        Settings(ref enabled, ref level);
        Require(enabled, "checkbox property write-back");

        io.AddMousePosEvent(first.Slider.X + 138, first.Slider.Y + 8);
        Settings(ref enabled, ref level);
        io.AddMouseButtonEvent(0, true);
        Settings(ref enabled, ref level);
        io.AddMouseButtonEvent(0, false);
        Settings(ref enabled, ref level);
        Require(level == 70 && enabled, "snapped ref edit");
        Console.WriteLine("Checkbox write-back and stepped slider passed.");
    }

    private static (Vector2 Check, Vector2 Slider) Settings(ref bool enabled, ref int level)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowPos(new Vector2(16, 16));
            ImGui.SetNextWindowSize(new Vector2(500, 300));
            using var window = ImGuiRaii.Window("Settings");
            Require(window.Succeed, "settings window");
            var ui = new Ui();
            var old = ImGui.GetStyle().ItemSpacing;
            Vector2 check;
            Vector2 slider;
            using (ui.Column().Gap(7).Begin())
            {
                check = ImGui.GetCursorScreenPos();
                if (ui.CheckBox("Enable").Changed(enabled, out var next))
                    enabled = next;
                slider = ImGui.GetCursorScreenPos();
                ImGui.SetNextItemWidth(200);
                ui.Slider("Level").Range(0, 100).Step(10).Draw(ref level);
            }
            Require(old == ImGui.GetStyle().ItemSpacing, "column restores style");
            return (check, slider);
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
            var before = GC.GetAllocatedBytesForCurrentThread();
            var ui = new Ui();
            var row = ui.Row().Gap(8).Begin();
            var editor = row.Edit(ui.TextInput("##query").Placeholder("Search"), keyword);
            var go = row.Button("Go").Primary().Tooltip("Search");
            row.Draw();
            Require(go.Max.X == right && go.Min.Y == start.Y, "input fits on first frame");
            var text = editor.Response;
            if (!text.Changed)
                Require(ReferenceEquals(text.Value, keyword), "reuse unchanged text");

            ui.Text("Settings").Muted().Draw();
            var activation = ui.Button("Remove").Danger().Disabled().Response();
            Require(!activation.Clicked, "disabled immediate action");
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
                    ui.Text("Row").Draw();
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
