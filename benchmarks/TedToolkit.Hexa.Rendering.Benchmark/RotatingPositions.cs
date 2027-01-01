using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

internal static partial class AssemblyCost
{
    // Unlike --interleave, one build drives three panels and changes scene
    // on every frame. Each panel sees the same 32 subsets in a different phase.
    private static IEnumerator<PoseBlock> RotatingPositions()
    {
        object owner = new();
        using var mesh = new Triangle(owner);
        using var a = new Recorder(owner);
        using var b = new Recorder(owner);
        using var c = new Recorder(owner);
        Recorder[] targets = [a, b, c];
        var scenes = new Scene[targets.Length];
        var storage = new long[targets.Length];
        var world = new long[targets.Length];
        var shuffled = new Picked[Selections * targets.Length][];
        Matrix4x4 camera = default;
        for (int i = 0; i < targets.Length; ++i)
        {
            var (scene, frames, _, _, _, view) =
                PrepareSelection("--position-culled", mesh, targets[i], false, true);
            scenes[i] = scene;
            camera = view;
            storage[i] = scene.StorageBytes;
            world[i] = scene.WorldUpdates;
            for (int j = 0; j < Selections; ++j)
                shuffled[j * targets.Length + i] = frames[(j + i * Selections / targets.Length) % Selections];
        }
        var ordered = Array.ConvertAll(shuffled, static frame => frame.OrderBy(p => p.Index).ToArray());
        for (int block = 0; ; ++block)
        {
            int order = (block ^ (block >> 1) ^ (block >> 3)) & 1;
            var frames = order == 0 ? ordered : shuffled;
            long initial = GC.GetAllocatedBytesForCurrentThread();
            long writes = 0, resolve = 0;
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < frames.Length; ++i)
            {
                int panel = i % scenes.Length;
                int phase = block * Selections + i / scenes.Length + 1;
                var frame = frames[i];
                long begin = Stopwatch.GetTimestamp();
                foreach (ref readonly var pick in frame.AsSpan())
                {
                    var node = pick.Node;
                    int step = (pick.Index + phase) % Finishes;
                    node.Position = new(pick.Index % Columns, pick.Index / Columns, (step + 0.5f) / Finishes - 0.5f);
                }
                long end = Stopwatch.GetTimestamp();
                _ = frame[0].Node.WorldMatrix;
                resolve += Stopwatch.GetTimestamp() - end;
                writes += end - begin;
                var target = targets[panel];
                Draw(target, scenes[panel], camera, culling: true);
                if (target.CommandsVisited != Visible || target.BoundsVisited != Visible ||
                    target.VisibleParts != Parts || target.Snapshots != 1)
                    throw new InvalidOperationException("Unexpected rotating scene replay.");
            }
            long total = Stopwatch.GetTimestamp() - start;
            if (block >= 32 && GC.GetAllocatedBytesForCurrentThread() != initial)
                throw new InvalidOperationException("Rotating position updates allocated.");
            for (int i = 0; i < scenes.Length; ++i)
                if (scenes[i].StorageBytes != storage[i] ||
                    scenes[i].WorldUpdates - world[i] != (block + 1L) * Selections * Visible)
                    throw new InvalidOperationException("Unexpected world updates or growth.");
            double us = 1e6 / Stopwatch.Frequency / frames.Length;
            yield return (order, total * us, writes * us, resolve * us, (total - writes - resolve) * us);
        }
    }
}
