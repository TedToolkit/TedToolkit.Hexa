using System.Diagnostics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

public partial class ButtonBenchmarks
{
    // Use explicit disposal here to place the timestamps on either side of submission.
    internal void Profile()
    {
        const int Frames = 32_768;
        const int Samples = 5;
        Console.WriteLine("Mean ns per frame   Begin   Rent   Configure   Submit   End   Total   Bytes");
        for (var pass = -3; pass < Samples; pass++)
        {
            long begin = 0, rent = 0, configure = 0, submit = 0, end = 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Frames; i++)
            {
                var a = Stopwatch.GetTimestamp();
                ImGui.NewFrame();
                ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
                var window = ImGuiRaii.Window("Benchmark");
                var b = Stopwatch.GetTimestamp();
                var row = Ui.Current.Row().Draw();
                var c = Stopwatch.GetTimestamp();
                AddButton(row);
                var d = Stopwatch.GetTimestamp();
                row.Dispose();
                var e = Stopwatch.GetTimestamp();
                window.Dispose();
                ImGui.EndFrame();
                var f = Stopwatch.GetTimestamp();
                begin += b - a;
                rent += c - b;
                configure += d - c;
                submit += e - d;
                end += f - e;
            }
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (pass < 0) continue;
            var scale = 1e9 / Stopwatch.Frequency / Frames;
            var total = begin + rent + configure + submit + end;
            Console.WriteLine($"Sample {pass + 1,2} {begin * scale,14:F0} {rent * scale,6:F0} {configure * scale,11:F0}" +
                $" {submit * scale,8:F0} {end * scale,5:F0} {total * scale,7:F0} {bytes,7}");
            if (bytes != 0) throw new InvalidOperationException("The warmed frame allocated managed memory.");
        }
    }
}
