using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

internal static partial class AssemblyCost
{
    private enum BatchEdit { Recolor, Animate, SplitMerge, Scattered }

    internal static void MaterialBatches(bool compare)
    {
        object owner = new();
        using var mesh = new Triangle(owner);
        const int side = 64, visible = side * side, finishes = 256;
        var nodes = new SceneNode[visible];
        var scene = new Scene(Parts);
        long initial = scene.StorageBytes;
        for (int i = 0; i < Parts; ++i)
        {
            var node = scene.Add(mesh).Material(Paint(i % finishes, finishes));
            if (i < visible)
                nodes[i] = node.Position(i % side, i / side, 0);
            else
                node.Position(side + i % Columns, i / Columns, 0);
        }
        const float center = (side - 1) / 2f;
        var camera = Matrix4x4.CreateTranslation(-center, -center, 0.5f) * Matrix4x4.CreateScale(2f / side, 2f / side, 1);
        using var panel = new Recorder(owner);
        Draw(panel, scene, camera);
        if (panel.VisibleParts != visible) throw new InvalidOperationException("Unexpected batch visibility.");
        // Independent material phases and submission order, fixed across runs.
        var shuffled = (SceneNode[])nodes.Clone();
        var phases = Enumerable.Range(0, AnimationSteps).ToArray();
        var random = new Random(42);
        random.Shuffle(shuffled);
        random.Shuffle(phases);
        var left = Paint(0, finishes);
        var right = Paint(1, finishes);
        long world = scene.WorldUpdates;
        foreach (int count in new[] { 128, 1024, visible })
        foreach (var edit in Enum.GetValues<BatchEdit>())
        {
            // Equalize the number of edits per sample for the same visible set.
            int frames = AnimationSteps / count;
            int frame = 0;
            var targets = edit == BatchEdit.Scattered ? shuffled : nodes;
            var times = new double[9];
            var warm = Stopwatch.StartNew();
            for (int batch = -1; batch < times.Length;)
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long storage = scene.StorageBytes;
                long start = Stopwatch.GetTimestamp();
                for (int f = 0; f < frames; ++f, ++frame)
                {
                    var common = (frame & 1) == 0 ? left : right;
                    bool split = edit == BatchEdit.Animate || (edit == BatchEdit.SplitMerge && (frame & 1) != 0);
                    if (edit == BatchEdit.Scattered)
                    {
                        for (int i = 0; i < count; ++i) targets[i].Material = Animated(frame, phases[i]);
                    }
                    else if (split)
                    {
                        for (int i = 0; i < count; ++i) targets[i].Material = Animated(frame, i);
                    }
                    else
                    {
                        for (int i = 0; i < count; ++i) targets[i].Material = common;
                    }
                    Draw(panel, scene, camera);
                    var expected = edit == BatchEdit.Scattered ? Animated(frame, phases[count - 1]) :
                        split ? Animated(frame, count - 1) : common;
                    if (batch >= 0 && (panel.CommandsVisited != count || (!compare && panel.BoundsVisited != 0) ||
                        panel.VisibleParts != visible || targets[count - 1].Material != expected))
                        throw new InvalidOperationException($"Incorrect {edit} replay.");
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
                times[batch++] = ticks * 1e6 / Stopwatch.Frequency / frames;
            }
            // 256 background finishes + 4,096 animations fit the next power of two.
            long maxStorage = (Parts + 1L) * sizeof(int) + 2 * visible * (EntryBudget + sizeof(int));
            if (!compare && scene.StorageBytes - initial > maxStorage)
                throw new InvalidOperationException("Batch exceeded the shared palette budget.");
            Array.Sort(times);
            Console.WriteLine($"{edit} {count}, {times[times.Length / 2]:F3} us, {panel.CommandsVisited} commands, 0 B GC");
            for (int i = 0; i < visible; ++i) nodes[i].Material = Paint(i % finishes, finishes);
            Draw(panel, scene, camera);
        }

        static Material Animated(int frame, int index) =>
            Material.Metal(Vector3.One, ((frame * visible + index) & (AnimationSteps - 1)) / (float)AnimationSteps);
    }
}
