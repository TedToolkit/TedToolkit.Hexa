using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

internal static partial class AssemblyCost
{
    private const int GroupSize = 256;
    private enum Edit { Pick, MoveAndPick, MoveGroup, RotateGroup }

    internal static void Density()
    {
        var owner = new object();
        using var mesh = new Triangle(owner);
        foreach (bool rotated in new[] { false, true })
        {
            var scene = new Scene(Parts);
            var group = scene.Group();
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.31f);
            SceneNode first = default;
            for (int i = 0; i < Parts - 1; ++i)
            {
                var node = (i < GroupSize ? group.Add(mesh) : scene.Add(mesh))
                    .Position(i % Columns, i / Columns, 0);
                if (rotated) node.Rotation(rotation).Scale(new Vector3(1, 0.75f, 1));
                if (i == 0) first = node;
            }
            using var panel = new Recorder(owner);
            var camera = Matrix4x4.CreateTranslation(-7.5f, -5.5f, 0.5f) * Matrix4x4.CreateScale(1f / 8, 1f / 6, 1);
            Draw(panel, scene, camera);
            var payload = scene.StorageBytes + scene.SpatialIndexBytes;
            Console.WriteLine($"{Parts} slots, rotated {rotated}, scene {scene.StorageBytes}, BVH {scene.SpatialIndexBytes}, {payload / 1048576.0:F3} MiB");
            MeasureRebuild(scene, first, mesh);
            foreach (var edit in Enum.GetValues<Edit>())
                if (rotated || edit != Edit.RotateGroup)
                    TimeEdits(scene, panel, camera, group, first, edit);
            if (scene.StorageBytes + scene.SpatialIndexBytes != payload || panel.Snapshots != 1)
                throw new InvalidOperationException("A warmed edit grew the scene or rebuilt the panel.");
        }
    }

    // Reuse the same slot and backing arrays. Structural changes invalidate the BVH.
    private static void MeasureRebuild(Scene scene, SceneNode first, Mesh mesh)
    {
        var times = new double[5];
        for (int i = -1; i < times.Length; ++i)
        {
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            first.Mesh = null;
            first.Mesh = mesh;
            if (scene.Pick(Vector3.UnitZ, -Vector3.UnitZ)?.Node != first)
                throw new InvalidOperationException("Lost the first placement during a rebuild.");
            if (i < 0) continue;
            if (GC.GetAllocatedBytesForCurrentThread() != bytes)
                throw new InvalidOperationException("An in-capacity rebuild allocated.");
            times[i] = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
        }
        Array.Sort(times);
        Console.WriteLine($"Rebuild, {times[times.Length / 2]:F3} ms, 0 B GC");
    }

    private static void TimeEdits(Scene scene, Recorder panel, in Matrix4x4 camera,
        SceneNode group, SceneNode first, Edit edit)
    {
        var samples = new double[9];
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.001f);
        var warm = Stopwatch.StartNew();
        int changes = edit switch { Edit.Pick => 0, Edit.MoveAndPick => 1, _ => GroupSize + 1 };
        for (int batch = -1; batch < samples.Length;)
        {
            long start = Stopwatch.GetTimestamp();
            long updates = scene.WorldUpdates;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; ++i)
            {
                var delta = new Vector3(0, 0, (1 - (i & 1)) * 0.1f);
                if (edit == Edit.RotateGroup) group.Rotation = (i & 1) == 0 ? turn : Quaternion.Identity;
                if (edit == Edit.MoveGroup) group.Position = delta;
                if (edit == Edit.MoveAndPick) first.Position = delta;
                if (scene.Pick(Vector3.UnitZ, -Vector3.UnitZ)?.Node != first)
                    throw new InvalidOperationException("Wrong object under the ray.");
                if (edit != Edit.Pick) Draw(panel, scene, camera);
            }
            long ticks = Stopwatch.GetTimestamp() - start;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            if ((allocated != 0 && batch >= 0) ||
                scene.WorldUpdates - updates != changes * Frames || panel.VisibleParts != WindowParts ||
                edit != Edit.Pick && panel.CommandsVisited != (edit == Edit.MoveAndPick ? 1 : 16))
                throw new InvalidOperationException($"{edit}: {allocated} B, " +
                    $"{scene.WorldUpdates - updates} updates, {panel.VisibleParts} visible, {panel.CommandsVisited} commands.");
            if (batch >= 0) samples[batch++] = ticks * 1e6 / Stopwatch.Frequency / Frames;
            else if (warm.ElapsedMilliseconds >= 300) batch = 0;
        }
        Array.Sort(samples);
        Console.WriteLine($"{edit}, {samples[samples.Length / 2]:F3} us, {changes} world updates, 0 B GC");
    }
}
