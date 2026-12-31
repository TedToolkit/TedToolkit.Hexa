using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

internal static class TextMeasurementChecks
{
    private const float FontSize = 16;
    private const float Wide = 1000;
    private const string Save = "Save###save";
    private const string Localized = "保存工作区设置###save";

    internal static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new(1024, 768);
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            ImFontPtr normal = io.Fonts.AddFontDefault();
            var config = ImGui.ImFontConfig();
            ImFontPtr wide;
            try
            {
                config.GlyphMinAdvanceX = FontSize * 2;
                wide = io.Fonts.AddFontDefault(config);
            }
            finally { config.Destroy(); }

            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc");
            if (File.Exists(path))
            {
                var chinese = io.Fonts.AddFontFromFileTTF(path, FontSize);
                Require(chinese != null, "load the Gallery CJK font");
                CheckFirstUse(chinese);
                var localized = Frame(chinese, label: Localized);
                Require(Frame(chinese) != localized, "CJK to English on the same font");
                Require(Frame(chinese, label: Localized) == localized, "return to CJK on the first frame");
                Console.WriteLine("Gallery CJK font metrics matched.");
            }

            // Include the hidden ID in the UTF-8 budget. Exercise 63 and 64 bytes
            // with identical visible captions, then a much longer suffix and a short one.
            var prefix = "保存###";
            var boundary = prefix + new string('a', 63 - System.Text.Encoding.UTF8.GetByteCount(prefix));
            var longer = boundary + "b";
            var longId = prefix + new string('界', 96);
            var expectedWidth = Frame(normal, label: boundary);
            Require(Frame(normal, label: longer) == expectedWidth && Frame(normal, label: longId) == expectedWidth
                && Frame(normal, label: prefix + "x") == expectedWidth, "caption cache boundary");
            CheckFirstUse(normal);
            CheckPathSwitch(io);
            var original = Frame(normal);
            Require(Frame(wide) != original, "different typeface metrics at identical size");
            Require(Frame(normal) == original, "original font restored");
            Require(Frame(normal, dpi: 1.5f) != original, "DPI change");
            Require(Frame(normal, label: Localized) != original, "translated caption with stable ID");
            Frame(normal, extra: true);
            Frame(normal, narrow: true);
            Frame(normal, mixed: true);
            LayoutStorage.InvalidateTextMeasurements();
            Require(Frame(normal) == original, "explicit invalidation and return to pure buttons");

            for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                if ((i & 31) == 0) LayoutStorage.InvalidateTextMeasurements();
                Frame((i & 1) == 0 ? normal : wide, (i & 2) == 0 ? 1 : 1.25f,
                    (i & 4) == 0 ? Save : (i & 64) == 0 ? Localized : longId, (i & 8) != 0, (i & 16) != 0, (i & 32) != 0);
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "measurement allocation");
            }
            CheckCaptionHistory(normal);
            Console.WriteLine($"Font, DPI, localization, overflow and spacer transitions passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        }
        finally
        {
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
        }
    }

    private static void CheckFirstUse(ImFontPtr font)
    {
        string[] labels = ["A#B", "Save#", "###hidden", "保存设置###save", "Réinitialiser##é",
            "音量 #1", "Menu\tOpen", "Next \U0001F680", "Apply###保存", "OK##a", "OK##b",
            new string('界', 21), new string('界', 21) + "A", new string('i', 64) + "###保存",
            "保存当前工作区设置到 Settings-103.json 并重新加载窗口",
            "将当前工作区的配置恢复为系统默认值并重新启动应用程序###reset"];
        // Draw first so the reference cannot load a missing glyph before the layout.
        // Run again with the glyphs available but the caption history cleared.
        foreach (var size in new[] { 13.25f, 17.5f, 23f })
        for (var pass = 0; pass < 2; pass++)
        {
            LayoutStorage.InvalidateTextMeasurements();
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Measurements").FillViewport().Borderless().Draw();
                using var active = ImGuiRaii.Font(font, size);
                var padding = 2 * ImGui.GetStyle().FramePadding.X;
                foreach (var label in labels)
                {
                    var row = window.Row(Alignment.End);
                    var button = row.Button(label);
                    button.Draw();
                    row.Submit(Wide);
                    var expected = MathF.Ceiling(ImGui.CalcTextSize(label, true).X + padding);
                    Require(button.Max.X - button.Min.X == expected, "first-use glyph or hidden ID");
                }
            }
            finally { ImGui.EndFrame(); }
        }
    }

    private static void CheckCaptionHistory(ImFontPtr font)
    {
        // Start with spare capacity, then force a smaller history without a list allocation.
        const int capacity = 96;
        LayoutStorage.Release();
        LayoutStorage.Reserve(1, capacity);
        string[] labels = [Save, Localized, "Änderungen speichern###save", "OK###save",
            "保存工作区并重新载入 Settings-103.json 文件###save"];
        int[] counts = [4, 2, 4, 2, 4, 2, capacity / 2, capacity, 2, 4];
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var step = (i + AllocationCheck.Warmup) % counts.Length;
            var label = labels[step % labels.Length];
            var count = counts[step];
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Measurements").FillViewport().Borderless().Draw();
                using var active = ImGuiRaii.Font(font, FontSize);
                var padding = 2 * ImGui.GetStyle().FramePadding.X;
                var expected = MathF.Ceiling(ImGui.CalcTextSize(label, true).X + padding);
                var before = GC.GetAllocatedBytesForCurrentThread();
                using var row = window.Row(Alignment.End);
                var first = row.Button(label);
                first.Draw();
                for (var j = 1; j < count; j++) row.Button("X").Draw();
                row.Submit(Wide);
                Require(first.Max.X - first.Min.X == expected, "correct width after eviction or stride change");
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "caption history allocated");
            }
            finally { ImGui.EndFrame(); }
        }
    }

    private static int _activations;

    private static void CheckPathSwitch(ImGuiIOPtr io)
    {
        _activations = 0;
        var point = Draw(false);
        io.AddMousePosEvent(point.X, point.Y);
        Draw(false);
        for (var i = 0; i < 2; i++)
        {
            io.AddMouseButtonEvent(0, true);
            Draw(i != 0);
            Require(_activations == i, "no activation before release");
            io.AddMouseButtonEvent(0, false);
            Draw(i == 0);
            Require(_activations == i + 1, "one activation across a spacer transition");
        }
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);

        static Vector2 Draw(bool mixed)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Measurements").FillViewport().Borderless().Draw();
                var row = window.Row();
                // Cross the inline encoding limit between press and release.
                // The visible text and layout path can change, the ### identity must survive.
                const string longCaption = "Open document with additional information about its destination###open";
                var first = row.Button(mixed ? longCaption : "Open###open");
                first.OnClick(static () => _activations++).Draw();
                if (mixed) row.Spacer();
                row.Button(mixed ? longCaption : "Open###open").OnClick(static () => throw new Exception("wrong button activated")).Draw();
                row.Dispose();
                return (first.Min + first.Max) / 2;
            }
            finally { ImGui.EndFrame(); }
        }
    }

    private static float Frame(ImFontPtr font, float dpi = 1, string label = Save,
        bool extra = false, bool narrow = false, bool mixed = false)
    {
        var style = ImGui.GetStyle();
        style.FontScaleDpi = dpi;
        ImGui.NewFrame();
        try
        {
            using var window = Ui.Window("Measurements").FillViewport().Borderless().Draw();
            using var active = ImGuiRaii.Font(font, FontSize);
            var origin = ImGui.GetCursorScreenPos();
            var padding = style.FramePadding;
            padding.X = extra ? 9 : 4;
            using var framePadding = ImGuiRaii.StyleVar(ImGuiStyleVar.FramePadding, padding);
            var gap = extra ? 7 : 3;
            var expected = MathF.Ceiling(ImGui.CalcTextSize(label, true).X + 2 * padding.X);
            var width = narrow ? expected : Wide;
            var row = window.Row(Alignment.End).Gap(gap);
            if (mixed) row.Text("A##b").Spacer();
            var cancel = row.Button("Cancel");
            cancel.OnClick(static () => throw new Exception("unexpected activation")).Draw();
            if (extra) row.Button("Apply").Draw();
            var save = row.Button(label);
            save.OnClick(static () => throw new Exception("unexpected activation")).Draw();
            var size = row.Submit(width);
            Require(save.Max.X - save.Min.X == expected, "measured visible label width");
            Require(ImGui.GetItemRectMax() == origin + size, "native group and measured bounds");
            if (!narrow)
            {
                Require(save.Max.X == origin.X + width && cancel.Min.Y == save.Min.Y, "current right edge");
                Require(size.X == width && ImGui.GetItemRectMax().X == save.Max.X, "group extent");
                if (!extra) Require(cancel.Max.X + gap == save.Min.X, "current gap");
            }
            else Require(save.Min.Y >= cancel.Max.Y, "narrow layout falls back before drawing");
            Require(ImGui.GetCursorScreenPos().Y >= save.Max.Y, "next control below the group");

            var enabled = false;
            using var partial = window.Row();
            Require(!partial.CheckBox("Network", ref enabled), "immediate checkbox");
            partial.Spacer();
            var response = partial.Button(label);
            response.Clicked();
            Require(response.Max.X == origin.X + window.Available.X, "spacer after early submission");
            partial.Button("More").OnClick(static () => throw new Exception("unexpected callback")).Draw();
            return expected;
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
