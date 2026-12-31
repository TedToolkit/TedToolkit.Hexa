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
                var localized = Frame(chinese, label: Localized);
                Require(Frame(chinese) != localized, "CJK to English on the same font");
                Require(Frame(chinese, label: Localized) == localized, "return to CJK on the first frame");
                Console.WriteLine("Gallery CJK font metrics matched.");
            }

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
                    (i & 4) == 0 ? Save : Localized, (i & 8) != 0, (i & 16) != 0, (i & 32) != 0);
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "measurement allocation");
            }
            Console.WriteLine($"Font, DPI, localization, overflow and spacer transitions passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        }
        finally
        {
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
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
                var row = window.Row().Draw();
                var first = row.Button("Open").CaptureResponse();
                first.OnClick(static () => _activations++);
                if (mixed) row.Spacer();
                row.Button("Open").OnClick(static () => throw new Exception("wrong button activated"));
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
            var row = window.Row(Alignment.End).Gap(gap).Draw();
            if (mixed) row.Text("A##b").Spacer();
            var cancel = row.Button("Cancel").CaptureResponse();
            cancel.OnClick(static () => throw new Exception("unexpected activation"));
            if (extra) row.Button("Apply").Draw();
            var save = row.Button(label).CaptureResponse();
            save.OnClick(static () => throw new Exception("unexpected activation"));
            var size = row.Submit(width);
            Require(save.Max.X - save.Min.X == expected, "measured visible label width");
            Require(save.Min == save.Response.Min && save.Max == save.Response.Max, "native and measured bounds");
            if (!narrow)
            {
                Require(save.Max.X == origin.X + width && cancel.Min.Y == save.Min.Y, "current right edge");
                Require(size.X == width && ImGui.GetItemRectMax().X == save.Max.X, "group extent");
                if (!extra) Require(cancel.Max.X + gap == save.Min.X, "current gap");
            }
            else Require(save.Min.Y >= cancel.Max.Y, "narrow layout falls back before drawing");
            Require(ImGui.GetCursorScreenPos().Y >= save.Max.Y, "next control below the group");

            var enabled = false;
            using var partial = window.Row().Draw();
            Require(!partial.CheckBox("Network", ref enabled), "immediate checkbox");
            partial.Spacer();
            var response = partial.Button(label).Response();
            Require(response.Max.X == origin.X + window.Available.X, "spacer after early submission");
            partial.Button("More").OnClick(static () => throw new Exception("unexpected callback"));
            return expected;
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
