using System.Diagnostics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI.Benchmark;

internal static partial class CostRunner
{
    private const int NormalBatch = 2048;
    private const int EventBatch = 256;
    private const int FramesPerScene = 20 * NormalBatch;
    private const int WarmupPairs = 4;
    private readonly record struct Sample(double Submit, double Frame);

    internal static void Run(string[] args)
    {
        if (args.Length == 2)
        {
            var cpu = int.Parse(args[1]);
            if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) || (uint)cpu >= IntPtr.Size * 8)
                throw new ArgumentOutOfRangeException(nameof(args));
            using var process = Process.GetCurrentProcess();
            process.ProcessorAffinity = (nint)1 << cpu;
            Console.WriteLine($"Logical processor {cpu}");
        }
        if (args[0] is "--cold" or "--stream")
        {
            Console.WriteLine($"Font {CostScenes.CaptionFont}, 16 px, 640 × 768");
            if (args[0] == "--cold") RunCold();
            else RunStream();
            return;
        }
        var host = new ButtonBenchmarks();
        host.Setup();
        try
        {
            if (args[0] == "--captions") CostScenes.ConfigureCaptions(requireFont: true);
            var scenes = new CostScenes();
            if (args[0] == "--row-stages")
            {
                scenes.ProfileRows();
                return;
            }
            CostScenes.Scene[] workloads = args[0] switch
            {
                "--captions" => CostScenes.Captions,
                "--windows" => [CostScenes.Scene.Window, CostScenes.Scene.Child, CostScenes.Scene.ReusedChild],
                "--events" => [CostScenes.Scene.DirectEvents, CostScenes.Scene.Actions, CostScenes.Scene.OneRight, CostScenes.Scene.AllRight, CostScenes.Scene.SiblingRead, CostScenes.Scene.EditorEvents],
                "--dynamic" => [CostScenes.Scene.Translated, CostScenes.Scene.Conditional,
                    CostScenes.Scene.Combined, CostScenes.Scene.Rotating, CostScenes.Scene.Churn,
                    CostScenes.Scene.Accented, CostScenes.Scene.HiddenId],
                "--layout" => [CostScenes.Scene.Actions, CostScenes.Scene.KnownWidth, CostScenes.Scene.Translated, CostScenes.Scene.Conditional],
                _ => [CostScenes.Scene.Toolbar, CostScenes.Scene.Preferences, CostScenes.Scene.Documents, CostScenes.Scene.Actions],
            };
            var frames = args[0] == "--cost" ? NormalBatch : EventBatch;
            var pairs = FramesPerScene / frames;
            if (args[0] == "--events")
                Console.WriteLine("Native and Fluent subscribe to the same events. SiblingRead queries a group before scope exit.");
            foreach (var scene in workloads) scenes.Verify(scene);
            // Warm all code paths before the first timed pair. A short, scene-local
            // warmup can leave the later scenes running instrumented Tier 0 code.
            var warmup = Stopwatch.StartNew();
            do
            {
                foreach (var scene in workloads)
                {
                    Batch(scenes, scene, false, NormalBatch, warmup: true);
                    Batch(scenes, scene, true, NormalBatch, warmup: true);
                }
            } while (warmup.Elapsed < TimeSpan.FromSeconds(2));
            Console.WriteLine($"Median ns over {pairs} alternating pairs of {frames} frames. All measured batches require zero managed bytes.");
            Console.WriteLine("Scene          Native UI   Fluent UI   UI delta   Native frame   Fluent frame   Frame delta");
            foreach (var scene in workloads)
            {
                var raw = new Sample[pairs];
                var fluent = new Sample[pairs];
                for (var i = -WarmupPairs; i < pairs; i++)
                {
                    var first = Batch(scenes, scene, (i & 1) != 0, frames);
                    var second = Batch(scenes, scene, (i & 1) == 0, frames);
                    if (i < 0) continue;
                    (raw[i], fluent[i]) = (i & 1) == 0 ? (first, second) : (second, first);
                }
                var a = Median(raw.Select(x => x.Submit));
                var b = Median(fluent.Select(x => x.Submit));
                var c = Median(raw.Select(x => x.Frame));
                var d = Median(fluent.Select(x => x.Frame));
                Console.WriteLine($"{scene,-13} {a,10:F1} {b,11:F1} {b / a - 1,10:P1} {c,14:F1} {d,14:F1} {d / c - 1,12:P1}");
            }
        }
        finally { host.Cleanup(); }
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private static Sample Batch(CostScenes scenes, CostScenes.Scene scene, bool fluent, int frames, bool warmup = false)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        long submit = 0;
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < frames; i++)
        {
            CostScenes.Begin();
            var entered = Stopwatch.GetTimestamp();
            if (fluent) scenes.Fluent(scene, i);
            else scenes.Native(scene, i);
            submit += Stopwatch.GetTimestamp() - entered;
            ImGui.Render();
        }
        var elapsed = Stopwatch.GetTimestamp() - start;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (!warmup && bytes != 0) throw new InvalidOperationException($"{scene}, fluent={fluent} allocated {bytes} bytes.");
        var scale = 1e9 / Stopwatch.Frequency / frames;
        return new(submit * scale, elapsed * scale);
    }
}
