using System.Diagnostics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

namespace TedToolkit.Hexa.UI.Benchmark;

internal sealed partial class CostScenes
{
    private enum Registration { None, Primary, Both, Churn }

    // Keep the stage timers out of the paired end-to-end measurements.
    internal void ProfileRows()
    {
        const int frames = 32_768;
        const int samples = 5;
        var modes = Enum.GetValues<Registration>();
        var warmup = Stopwatch.StartNew();
        Console.WriteLine("Mean ns per row      Rent     Declare    Close     Total    Bytes");
        for (var pass = -1; pass < samples;)
        {
            foreach (var mode in modes)
            {
                long rent = 0, declare = 0, close = 0;
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < frames; i++)
                {
                    Begin();
                    using (var window = Ui.Window(Title).Draw())
                    {
                        var start = Stopwatch.GetTimestamp();
                        var row = window.Row(Alignment.End);
                        var opened = Stopwatch.GetTimestamp();
                        foreach (var label in mode == Registration.Churn ? Labels(Scene.Churn, i) : _actions)
                        {
                            var button = row.Button(label);
                            if (mode == Registration.Both) button = button.OnRightClick(_activate);
                            if (mode != Registration.None) button = button.OnClick(_activate);
                            button.Draw();
                        }
                        var declared = Stopwatch.GetTimestamp();
                        row.Dispose();
                        var closed = Stopwatch.GetTimestamp();
                        rent += opened - start;
                        declare += declared - opened;
                        close += closed - declared;
                    }
                    ImGui.Render();
                }
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass < 0) continue;
                if (bytes != 0) throw new InvalidOperationException($"{mode} allocated {bytes} bytes.");
                var scale = 1e9 / Stopwatch.Frequency / frames;
                Console.WriteLine($"{mode,-16} {rent * scale,8:F1} {declare * scale,10:F1} {close * scale,8:F1}" +
                    $" {(rent + declare + close) * scale,9:F1} {bytes,8}");
            }
            if (warmup.Elapsed >= TimeSpan.FromSeconds(2)) pass++;
        }
    }
}
