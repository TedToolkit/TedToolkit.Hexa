using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;
using TedToolkit.Hexa.UI.Styles;
using TedToolkit.Hexa.UI.Themes;

internal static class ComponentChecks
{
    private const int Width = 600;

    private sealed class Setting : LayoutComponent
    {
        private readonly UiState<bool> _enabled = new(false);
        internal bool Enabled => _enabled.Value;
        internal int Draws;
        internal int Clicks;

        public override void Compose(Layout content)
        {
            content.Text("Network");
            content.CheckBox("Enabled", _enabled);
            content.Button("Apply");
        }

        public override void OnDrawn(Layout content)
        {
            Draws++;
            if (content.ClickedIndex.HasValue)
                Clicks++;
        }
    }

    private sealed class Page : LayoutComponent
    {
        internal readonly Setting First = new();
        internal readonly Setting Second = new();
        internal bool Swap;
        internal int Frames;

        public override void Compose(Layout content)
        {
            using var grid = content.Grid().Columns(2).Draw();
            grid.Add(Swap ? Second : First);
            grid.Add(Swap ? First : Second);
        }

        public override void OnDrawn(Layout content)
        {
            Frames++;
            Require(First.Draws == Frames && Second.Draws == Frames, "children finish before parent exactly once");
        }
    }

    internal static void Run(ImGuiIOPtr io)
    {
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        var page = new Page();
        Vector2 check = default, button = default;
        long Frame(bool swap = false)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Start(io);
                Require(window.Succeed, "visible component test");
                var style = ImGui.GetStyle();
                check = ImGui.GetCursorScreenPos() + new Vector2(ImGui.GetFrameHeight() / 2,
                    ImGui.GetTextLineHeightWithSpacing() + ImGui.GetFrameHeight() / 2);
                button = check + Vector2.UnitY * (ImGui.GetFrameHeight() + style.ItemSpacing.Y);
                page.Swap = swap;
                var before = GC.GetAllocatedBytesForCurrentThread();
                Ui.Current.Draw(page, Width);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }
        void Press(Vector2 target)
        {
            io.AddMousePosEvent(target.X, target.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
        }
        Frame();
        Press(check);
        io.AddMouseButtonEvent(0, false);
        Frame();
        Require(page.First.Enabled && !page.Second.Enabled, "same-label state ownership");
        Press(check);
        Frame(true);
        io.AddMouseButtonEvent(0, false);
        Frame(true);
        Require(page.First.Enabled && !page.Second.Enabled, "no click on replacement");
        Press(check);
        io.AddMousePosEvent(check.X + (Width + ImGui.GetStyle().ItemSpacing.X) / 2, check.Y);
        Frame(true);
        io.AddMouseButtonEvent(0, false);
        Frame(true);
        Require(!page.First.Enabled && !page.Second.Enabled, "active identity follows instance");
        Press(button);
        io.AddMouseButtonEvent(0, false);
        Frame();
        Frame();
        Require(page.First.Clicks == 1 && page.Second.Clicks == 0, "one business action");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame(i % 2 == 0);
            Require(i < 0 || bytes == 0, "component allocation");
        }
        Console.WriteLine($"Same-label components changing order, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        CheckMounts(io);
        CheckEditors(io);
        CheckPresets(io);
        LayoutStorage.Release();
    }

    private static ImGuiRaii.WindowDisposable0 Start(ImGuiIOPtr io)
    {
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(io.DisplaySize);
        return ImGuiRaii.Window("Components");
    }

    private static void CheckMounts(ImGuiIOPtr io)
    {
        ImGui.NewFrame();
        try
        {
            using var window = Start(io);
            Require(window.Succeed, "visible mounts");
            var item = new Setting();
            var grid = Ui.Current.Grid().Columns(2).Draw();
            grid.Add(item);
            try { grid.Add(item); throw new Exception("Duplicate mount accepted."); }
            catch (InvalidOperationException) { }
            grid.Add(item, key: 42);
            grid.Submit();
            Require(item.Draws == 2, "explicit second mount");
        }
        finally { ImGui.EndFrame(); }
    }

    private static void CheckEditors(ImGuiIOPtr io)
    {
        var volume = new UiState<int>(0);
        var gain = new UiState<float>(.25f);
        var balance = new UiState<double>(.5);
        var name = new UiState<string>("");
        Vector2 slider = default, editor = default;
        long Frame()
        {
            ImGui.NewFrame();
            try
            {
                using var window = Start(io);
                Require(window.Succeed, "visible editors");
                var label = ImGui.GetTextLineHeightWithSpacing();
                var frame = ImGui.GetFrameHeight();
                slider = ImGui.GetCursorScreenPos() + new Vector2(Width * .7f, label + frame / 2);
                editor = slider + Vector2.UnitY * (label + frame + ImGui.GetStyle().ItemSpacing.Y);
                var before = GC.GetAllocatedBytesForCurrentThread();
                var form = Ui.Current.Column().Draw();
                form.Slider("Volume").Range(0, 100).Step(5).Draw(volume);
                form.TextInput("Name").Placeholder("Device").Draw(name);
                form.Slider("Gain").Range(0f, 1f).Disabled().Draw(gain);
                form.Slider("Balance").Range(0d, 1d).Draw(balance);
                form.Submit(Width);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }
        void Click(Vector2 target)
        {
            io.AddMousePosEvent(target.X, target.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
        }
        Frame();
        Click(slider);
        Require(volume.Value == 70, "slider writes stepped value");
        Click(editor);
        io.AddInputCharactersUTF8("中文");
        Frame();
        Require(name.Value == "中文", "bound UTF-8 editor writes value");
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame();
            Require(i < 0 || bytes == 0, "bound editor allocation");
        }
        Console.WriteLine($"Bound slider and UTF-8 input, {AllocationCheck.Samples} stable frames allocated 0 managed bytes.");
    }

    private static void CheckPresets(ImGuiIOPtr io)
    {
        var style = ImGui.GetStyle();
        Theme.Jade.Light().Apply();
        var padding = style.FramePadding;
        var surface = style.Colors[(int)ImGuiCol.WindowBg];
        var compact = Theme.Indigo.Dark().Density(Density.Compact).Rounding(Rounding.None).Accent(0x8275ff);
        compact.Apply();
        Require(style.FrameRounding == 0 && style.FramePadding.Y < padding.Y &&
            style.Colors[(int)ImGuiCol.WindowBg] != surface, "dark and compact");
        compact.Apply(2);
        var scaled = style.FramePadding;
        compact.Apply(2);
        Require(style.FramePadding == scaled, "repeatable DPI scaling");
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{"preset":"Indigo","mode":"Dark","density":"Compact","rounding":"None","accent":"#8275FF"}""");
            Require(Theme.Load(file) == compact, "configuration parity");
            File.WriteAllText(file, """{"preset":"Jade","accent":"#123"}""");
            try { Theme.Load(file); throw new Exception("bad accent accepted"); }
            catch (InvalidDataException) { }
        }
        finally { File.Delete(file); }

        var sample = new Preferences();
        foreach (var preset in new[] { Theme.Jade, Theme.Indigo })
        {
            preset.Apply();
            var normal = style.Colors[(int)ImGuiCol.Button];
            var foreground = style.Colors[(int)ImGuiCol.Text];
            var border = style.FrameBorderSize;
            for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            {
                ImGui.NewFrame();
                try
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    sample.Draw(preset == Theme.Jade, chinese: true);
                    using var window = Start(io);
                    Require(window.Succeed, "semantic button test window");
                    var ui = Ui.Current;
                    ui.Button("Link").Link().Draw();
                    ui.Button("Alt").Outline().Draw();
                    ui.Button("More").Secondary().Draw();
                    ui.Button("Remove").Danger().Draw();
                    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    Require(i < 0 || bytes == 0, "theme allocation");
                    Require(style.Colors[(int)ImGuiCol.Button] == normal && style.Colors[(int)ImGuiCol.Text] == foreground &&
                        style.FrameBorderSize == border, "native style restoration");
                }
                finally { ImGui.EndFrame(); }
            }
            Console.WriteLine($"{(preset == Theme.Jade ? "Jade" : "Indigo")} preferences, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
