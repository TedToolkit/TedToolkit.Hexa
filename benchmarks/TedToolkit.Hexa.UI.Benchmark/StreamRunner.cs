using System.Diagnostics;
using Hexa.NET.ImGui;
using ktsu.ImGui.Markdown;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Benchmark;
using TedToolkit.Hexa.UI.Markdown;

internal static partial class CostRunner
{
    private const int ColdPairs = 25;
    private const int StreamPairs = 64;

    private static void RunCold()
    {
        var scenes = new CostScenes();
        Console.WriteLine($"First draw through Render, {ColdPairs} fresh atlas pairs per scene. Mean us per frame within each sample.");
        foreach (var scene in Enum.GetValues<CostScenes.Cold>())
        {
            var native = new double[ColdPairs];
            var fluent = new double[ColdPairs];
            var glyphs = 0;
            long maxBytes = 0;
            for (var i = -WarmupPairs; i < ColdPairs; i++)
            {
                var reverse = (i & 1) != 0;
                var first = scenes.FirstDraw(scene, reverse);
                var second = scenes.FirstDraw(scene, !reverse);
                var (a, b) = reverse ? (second, first) : (first, second);
                CostScenes.CheckCold(scene, a, b);
                if (i < 0) continue;
                glyphs = b.Glyphs;
                maxBytes = Math.Max(maxBytes, Math.Max(a.Bytes, b.Bytes));
                native[i] = a.Ticks * 1e6 / Stopwatch.Frequency / a.Frames.Length;
                fluent[i] = b.Ticks * 1e6 / Stopwatch.Frequency / b.Frames.Length;
            }
            Report(scene.ToString(), native, fluent);
            Console.WriteLine($"  {glyphs} cold Han glyphs, max managed bytes {maxBytes}");
        }
    }

    private static void Report(string name, double[] native, double[] fluent)
    {
        var a = Median(native);
        var b = Median(fluent);
        Console.WriteLine($"{name,-12} native {a:F3} us   Fluent {b:F3} us   delta {b / a - 1:P2}");
    }

    private static void RunStream()
    {
        var context = ImGui.CreateContext();
        try
        {
            CostScenes.OpenChat(requireFont: true);
            var scenes = new CostScenes();
            scenes.PrepareStream();
            scenes.VerifyStream();
            var modes = Enum.GetValues<CostScenes.StreamMode>();
            var timer = Stopwatch.StartNew();
            do
            {
                foreach (var mode in modes)
                {
                    StreamBatch(scenes, mode, false);
                    StreamBatch(scenes, mode, true);
                }
            } while (timer.Elapsed < TimeSpan.FromSeconds(2));

            Console.WriteLine($"{StreamPairs} paired replies, {CostScenes.Steps} frames each, {scenes.ReplyBytes} UTF-8 bytes.");
            foreach (var mode in modes)
            {
                var native = new double[StreamPairs];
                var fluent = new double[StreamPairs];
                for (var i = 0; i < StreamPairs; i++)
                {
                    var reverse = (i & 1) != 0;
                    var first = StreamBatch(scenes, mode, reverse);
                    var second = StreamBatch(scenes, mode, !reverse);
                    (native[i], fluent[i]) = reverse ? (second, first) : (first, second);
                }
                Report(mode.ToString(), native, fluent);
            }
            Console.WriteLine("Both paths allocated zero managed bytes during all measured batches.");
            ProfileMarkdown(scenes);
        }
        finally { CostScenes.CloseChat(context); }
    }

    private static double StreamBatch(CostScenes scenes, CostScenes.StreamMode mode, bool fluent)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < CostScenes.Steps; i++)
            scenes.StreamFrame(fluent, mode, i);
        var elapsed = Stopwatch.GetTimestamp() - start;
        if (GC.GetAllocatedBytesForCurrentThread() != before)
            throw new InvalidOperationException($"{mode} allocated during streaming.");
        return elapsed * 1e6 / Stopwatch.Frequency / CostScenes.Steps;
    }

    // Full parsing and formatting are a separate workload from literal previews.
    private static void ProfileMarkdown(CostScenes scenes)
    {
        var config = new MarkdownConfig();
        var view = new MarkdownView(config);
        var completed = new MarkdownDocument(scenes.Prefix(CostScenes.Steps - 1));
        // Exercise the same parsed sources before either timed path. This also
        // catches differences in fonts, wrapping and cached completed content.
        for (var step = 0; step <= CostScenes.Steps; step++)
        {
            var changing = step < CostScenes.Steps;
            DrawMarkdown(false, changing, step);
            var expected = CostScenes.Capture("ktsu");
            DrawMarkdown(true, changing, step);
            CostScenes.CheckGeometry("MarkdownView", expected);
        }
        var timer = Stopwatch.StartNew();
        do
        {
            BatchMarkdown(false, true);
            BatchMarkdown(true, true);
            BatchMarkdown(true, false);
            BatchMarkdown(false, false);
        } while (timer.Elapsed < TimeSpan.FromSeconds(2));

        const int pairs = 24;
        foreach (var changing in new[] { true, false })
        {
            var native = new double[pairs];
            var fluent = new double[pairs];
            var directBytes = new double[pairs];
            var viewBytes = new double[pairs];
            for (var i = -WarmupPairs; i < pairs; i++)
            {
                var reverse = (i & 1) != 0;
                var first = BatchMarkdown(reverse, changing);
                var second = BatchMarkdown(!reverse, changing);
                if (i < 0) continue;
                var (a, b) = reverse ? (second, first) : (first, second);
                native[i] = a.Time;
                fluent[i] = b.Time;
                directBytes[i] = a.Bytes;
                viewBytes[i] = b.Bytes;
            }
            Report(changing ? "Markdown" : "Completed", native, fluent);
            Console.WriteLine($"  ktsu {Median(directBytes):F0} B/frame, MarkdownView {Median(viewBytes):F0} B/frame.");
        }

        (double Time, double Bytes) BatchMarkdown(bool wrapped, bool changing)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var step = 0; step < CostScenes.Steps; step++)
                DrawMarkdown(wrapped, changing, step);
            var ticks = Stopwatch.GetTimestamp() - start;
            return (ticks * 1e6 / Stopwatch.Frequency / CostScenes.Steps,
                (GC.GetAllocatedBytesForCurrentThread() - before) / (double)CostScenes.Steps);
        }

        void DrawMarkdown(bool wrapped, bool changing, int step)
        {
            CostScenes.Begin();
            var source = scenes.Prefix(changing ? step : CostScenes.Steps - 1);
            if (wrapped)
            {
                using var chat = Ui.Window("Workspace").Draw();
                view.Draw(source);
            }
            else
            {
                ImGui.Begin("Workspace");
                try { (changing ? new MarkdownDocument(source) : completed).Render(config); }
                finally { ImGui.End(); }
            }
            ImGui.Render();
        }
    }
}
