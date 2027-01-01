using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

// CI budgets cover work and retained payloads. Report wall time without tying CI to a CPU model.
internal static partial class AssemblyCost
{
    private const int Columns = 400, Parts = 100_000, Frames = 1024;
    private const int WindowParts = 16 * 12;
    private static readonly Vertex[] Vertices =
    [
        new(new(-0.25f, -0.25f, 0), Vector3.UnitZ), new(new(0.25f, -0.25f, 0), Vector3.UnitZ),
        new(new(0, 0.25f, 0), Vector3.UnitZ),
    ];

    private sealed class Triangle : Mesh
    {
        internal const float Depth = 0.25f;
        internal Triangle(object owner, bool offset = false) : base(owner)
        {
            var vertices = offset ? Array.ConvertAll(Vertices, static v =>
                v with { Position = v.Position + new Vector3(0, 0, Depth) }) : Vertices;
            EnablePicking(vertices, [0, 1, 2]);
        }
        protected override void Release() { }
    }

    private sealed class Recorder(object device) : RenderTarget(device)
    {
        protected override void Resize(int width, int height) { }
        protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws) { }
        protected override void Release() { }
    }

    private static Scene Create(Mesh mesh, int count, bool reserve)
    {
        var scene = new Scene(reserve ? count : 0);
        for (int i = 0; i < count; i++) scene.Add(mesh).Position(i % Columns, i / Columns, 0);
        return scene;
    }

    private static Matrix4x4 Camera(float x) =>
        Matrix4x4.CreateTranslation(-x, -8.5f, 0.5f) * Matrix4x4.CreateScale(1f / 8, 1f / 6, 1);

    private static void Draw(RenderTarget panel, Scene scene, in Matrix4x4 camera, bool culling = true)
    {
        using var view = panel.Begin(800, 480, camera, Vector4.UnitW, culling: culling);
        view.Draw(scene);
    }

    internal static void Run()
    {
        var owner = new object();
        using var mesh = new Triangle(owner);
        foreach (int count in new[] { 10_000, Parts })
        {
            var scene = Create(mesh, count, true);
            using var panel = new Recorder(owner);
            var start = Camera(32.5f);
            Draw(panel, scene, start);
            if (panel.VisibleParts != WindowParts || panel.CulledParts != count - WindowParts ||
                scene.StorageBytes > count * 85L || scene.SpatialIndexBytes > count * 69L ||
                panel.CommandStorageBytes > 4L * (count + 1) + 40 * 1024)
                throw new InvalidOperationException("Visibility or reserved storage budget exceeded.");
            Report(scene, panel, count, "reserved");
            Measure(scene, panel, count, 0);
            Measure(scene, panel, count, 0.1f);
            Measure(scene, panel, count, 1);
            using var full = new Recorder(owner);
            Draw(full, scene, start, culling: false);
            Report(scene, full, count, "all submitted");
            CheckRootSkipping(scene, full, count);
        }

        var grown = Create(mesh, Parts, false);
        using var unreserved = new Recorder(owner);
        Draw(unreserved, grown, Camera(32.5f));
        Report(grown, unreserved, Parts, "automatic growth");
    }

    private static void CheckRootSkipping(Scene scene, RenderTarget panel, int count)
    {
        var wide = Matrix4x4.CreateScale(1f / (2 * Columns)) * Matrix4x4.CreateTranslation(0, 0, 0.5f);
        foreach (int offset in new[] { 0, 2 })
        {
            Draw(panel, scene, wide * Matrix4x4.CreateTranslation(offset, 0, 0));
            long snapshots = panel.Snapshots;
            for (int i = 0; i < Frames; ++i)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Draw(panel, scene, wide * Matrix4x4.CreateTranslation(offset + (1 + (i & 1)) * 0.1f, 0, 0));
                if (before != GC.GetAllocatedBytesForCurrentThread() || panel.BoundsVisited != 1 ||
                    panel.LeavesTested != 0 || panel.CommandsVisited != 0 || panel.Snapshots != snapshots ||
                    panel.VisibleParts != (offset == 0 ? count : 0))
                    throw new InvalidOperationException("A fully contained or excluded scene did not skip its root.");
            }
        }
    }

    private static void Measure(Scene scene, RenderTarget panel, int count, float step)
    {
        var start = Camera(32.5f);
        var end = Camera(32.5f + step);
        var times = new double[9];
        int maxVisits = 0, maxLeaves = 0, maxCommands = 0;
        long updates = scene.WorldUpdates;
        var warmup = Stopwatch.StartNew();
        for (int batch = -1; batch < times.Length;)
        {
            long ticks = Stopwatch.GetTimestamp();
            for (int frame = 0; frame < Frames; frame++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Draw(panel, scene, (frame & 1) == 0 ? start : end);
                if (batch < 0) continue;
                if (before != GC.GetAllocatedBytesForCurrentThread() || panel.VisibleParts != WindowParts ||
                    panel.CulledParts != count - WindowParts || panel.Snapshots != 1 || scene.WorldUpdates != updates)
                    throw new InvalidOperationException("Camera motion allocated, rebuilt or lost a part.");
                maxVisits = Math.Max(maxVisits, panel.BoundsVisited);
                maxLeaves = Math.Max(maxLeaves, panel.LeavesTested);
                maxCommands = Math.Max(maxCommands, panel.CommandsVisited);
            }
            if (batch >= 0) times[batch++] = (Stopwatch.GetTimestamp() - ticks) * 1e6 / Stopwatch.Frequency / Frames;
            else if (warmup.ElapsedMilliseconds >= 300) batch = 0;
        }
        if (maxVisits > (step == 0 ? 0 : 2048) || maxLeaves > 512 ||
            maxCommands > (step < 1 ? 0 : 24) || (step == 1 && maxCommands == 0))
            throw new InvalidOperationException($"Camera budget exceeded: {maxVisits} boxes, {maxLeaves} leaves, {maxCommands} draws.");
        Array.Sort(times);
        Console.WriteLine($"step {step:F1}, {times[times.Length / 2]:F3} us, {maxVisits} boxes, {maxLeaves} leaves, {maxCommands} commands, 0 B GC");
    }

    private static void Report(Scene scene, RenderTarget panel, int count, string label) =>
        Console.WriteLine($"{count} {label}, {panel.VisibleParts} visible, nodes {scene.StorageBytes}, index {scene.SpatialIndexBytes}, panel {panel.CommandStorageBytes} bytes");

    internal static void RunGpu(GpuDevice device)
    {
        using var mesh = device.CreateMesh(Vertices, [0, 1, 2], pickable: false);
        var scene = Create(mesh, Parts, true);
        foreach (bool cull in new[] { true, false })
        {
            using var panel = device.CreateTarget();
            Draw(panel, scene, Camera(32.5f), cull);
            device.WaitIdle();
            if (panel.VisibleParts != (cull ? WindowParts : Parts) || panel.InstanceBytes != panel.VisibleParts * 128L)
                throw new InvalidOperationException("Unexpected first assembly upload.");
            Console.WriteLine($"cull {cull}, {panel.VisibleParts} parts, panel {panel.CommandStorageBytes}, batch {panel.BatchStorageBytes}, " +
                $"GPU capacity {panel.InstanceCapacityBytes}, transfer {panel.TransferCapacityBytes}, uploaded {panel.InstanceBytes} bytes.");
            if (panel.BatchStorageBytes > panel.VisibleParts * 32L ||
                panel.InstanceCapacityBytes > panel.VisibleParts * 256L ||
                panel.TransferCapacityBytes != panel.InstanceBytes)
                throw new InvalidOperationException("Instance storage exceeded its budget.");
            if (!cull) continue;
            long initial = panel.InstanceBytes;
            Draw(panel, scene, Camera(32.6f));
            if (panel.InstanceBytes != initial || panel.VisibleParts != WindowParts)
                throw new InvalidOperationException("An unchanged visible set uploaded instances.");
            for (int i = -128; i < Frames; i++)
            {
                long previous = panel.InstanceBytes;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Draw(panel, scene, Camera(32.5f + (i & 1)));
                if (i < 0) continue;
                if (before != GC.GetAllocatedBytesForCurrentThread() || panel.VisibleParts != WindowParts ||
                    panel.InstanceBytes - previous is < 128 or > 24 * 128 || panel.DrawCalls != 1)
                    throw new InvalidOperationException("Unexpected GPU camera work.");
            }
            device.WaitIdle();
            Console.WriteLine($"{Frames} camera pans, 0 B GC, at most 24 changed records per frame.");
        }
    }
}
