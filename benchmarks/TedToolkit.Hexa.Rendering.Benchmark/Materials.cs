using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

internal static partial class AssemblyCost
{
    private enum PaintEdit { Repeat, Switch, Animate }

    internal static void Materials()
    {
        const int EntryBudget = 40; // A material and two integers on x64.
        object owner = new();
        using var mesh = new Triangle(owner);
        var camera = Camera(32.5f);
        foreach (int colors in new[] { 0, 1, 2, 256, Parts })
        {
            var scene = new Scene(Parts);
            long initial = scene.StorageBytes;
            SceneNode sample = default;
            for (int i = 0; i < Parts; ++i)
            {
                var node = scene.Add(mesh).Position(i % Columns, i / Columns, 0);
                if (colors > 0) node.Material = Paint(i % colors, colors);
                if (i == 3 * Columns + 25) sample = node;
            }
            using var panel = new Recorder(owner);
            Draw(panel, scene, camera);
            long payload = scene.StorageBytes + scene.SpatialIndexBytes;
            Console.WriteLine($"{colors} custom materials: scene {scene.StorageBytes}, index {scene.SpatialIndexBytes}, total {payload / 1048576.0:F3} MiB");
            long materialBytes = scene.StorageBytes - initial;
            long maxBytes = colors switch
            {
                0 => 0,
                1 or 2 => (Parts + 1L) * sizeof(int) + 2 * EntryBudget,
                256 => (Parts + 1L) * sizeof(int) + 256 * (EntryBudget + sizeof(int)),
                _ => (Parts + 1L) * System.Runtime.CompilerServices.Unsafe.SizeOf<Material>(),
            };
            if (materialBytes > maxBytes || panel.VisibleParts != WindowParts)
                throw new InvalidOperationException($"Unexpected material storage or visibility for {colors} colors.");
            if (colors < 2) continue;
            foreach (var edit in Enum.GetValues<PaintEdit>())
                TimeMaterial(scene, panel, sample, camera, edit, colors);
        }
    }

    private static Material Paint(int index, int count) =>
        Material.Paint(new Vector3((float)index / count, 0.6f, 0.7f));

    private static void TimeMaterial(Scene scene, Recorder panel, SceneNode sample,
        in Matrix4x4 camera, PaintEdit edit, int colors)
    {
        var left = Paint(0, colors);
        var right = Paint(1, colors);
        var times = new double[9];
        int sequence = 0;
        const int AnimationSteps = 1 << 16;
        long world = scene.WorldUpdates;
        var warm = Stopwatch.StartNew();
        for (int batch = -1; batch < times.Length;)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long storage = scene.StorageBytes;
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < Frames; ++i)
            {
                var value = edit switch
                {
                    PaintEdit.Repeat => left,
                    PaintEdit.Switch => (i & 1) == 0 ? right : left,
                    _ => Material.Metal(Vector3.One, (sequence++ % AnimationSteps) / (float)AnimationSteps),
                };
                sample.Material = value;
                Draw(panel, scene, camera);
                if (batch >= 0 && (panel.CommandsVisited != (edit == PaintEdit.Repeat ? 0 : 1) ||
                    sample.Material != value || panel.VisibleParts != WindowParts))
                    throw new InvalidOperationException($"Incorrect {edit} submission.");
            }
            long ticks = Stopwatch.GetTimestamp() - start;
            if (batch < 0)
            {
                if (warm.ElapsedMilliseconds >= 300) batch = 0;
                continue;
            }
            if (GC.GetAllocatedBytesForCurrentThread() != bytes || scene.StorageBytes != storage ||
                scene.WorldUpdates != world || panel.Snapshots != 1)
                throw new InvalidOperationException($"{edit} allocated, grew storage or invalidated the scene.");
            times[batch++] = ticks * 1e6 / Stopwatch.Frequency / Frames;
        }
        Array.Sort(times);
        Console.WriteLine($"{edit}, {times[times.Length / 2]:F3} us, {panel.CommandsVisited} commands, 0 B GC");
    }
}
