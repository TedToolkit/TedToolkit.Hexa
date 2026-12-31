using System.Diagnostics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI.Benchmark;

internal static class CostRunner
{
    private const int Frames = 2048;
    private const int Pairs = 20;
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
        var host = new ButtonBenchmarks();
        host.Setup();
        try
        {
            var scenes = new CostScenes();
            var workloads = Enum.GetValues<CostScenes.Scene>();
            foreach (var scene in workloads) scenes.Verify(scene);
            // Warm all code paths before the first timed pair. A short, scene-local
            // warmup can leave the later scenes running instrumented Tier 0 code.
            var warmup = Stopwatch.StartNew();
            do
            {
                foreach (var scene in workloads)
                {
                    Batch(scenes, scene, false, warmup: true);
                    Batch(scenes, scene, true, warmup: true);
                }
            } while (warmup.Elapsed < TimeSpan.FromSeconds(2));
            Console.WriteLine($"Median ns over {Pairs} alternating pairs of {Frames} frames. All measured batches require zero managed bytes.");
            Console.WriteLine("Scene          Native UI   Fluent UI   UI delta   Native frame   Fluent frame   Frame delta");
            foreach (var scene in workloads)
            {
                var raw = new Sample[Pairs];
                var fluent = new Sample[Pairs];
                for (var i = -4; i < Pairs; i++)
                {
                    var first = Batch(scenes, scene, (i & 1) != 0);
                    var second = Batch(scenes, scene, (i & 1) == 0);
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
        return (sorted[Pairs / 2 - 1] + sorted[Pairs / 2]) / 2;
    }

    private static Sample Batch(CostScenes scenes, CostScenes.Scene scene, bool fluent, bool warmup = false)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        long submit = 0;
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < Frames; i++)
        {
            CostScenes.Begin();
            var entered = Stopwatch.GetTimestamp();
            if (fluent) scenes.Fluent(scene);
            else scenes.Native(scene);
            submit += Stopwatch.GetTimestamp() - entered;
            ImGui.Render();
        }
        var elapsed = Stopwatch.GetTimestamp() - start;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (!warmup && bytes != 0) throw new InvalidOperationException($"{scene}, fluent={fluent} allocated {bytes} bytes.");
        var scale = 1e9 / Stopwatch.Frequency / Frames;
        return new(submit * scale, elapsed * scale);
    }
}
