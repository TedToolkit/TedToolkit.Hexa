global using PoseBlock = (int Order, double Total, double Writes, double Resolve, double Replay);
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

internal static partial class AssemblyCost
{
    private readonly record struct Picked(SceneNode Node, int Index);

    internal static bool IsSelection(string option) => option is "--material-changing" or
        "--position-changing" or "--transform-changing" or "--transform-culled";

    internal static bool IsReplayControl(string option) => option is
        "--position-culled" or "--transform-offset" or "--transform-hidden" or "--transform-partial";

    internal static void ChangingSelection(string option, GpuDevice? device = null, bool compare = false, bool paired = false)
    {
        if (paired)
        {
            Paired(option);
            return;
        }
        bool material = option == "--material-changing", translation = option is "--position-changing" or "--position-culled";
        bool cull = option == "--transform-culled" || IsReplayControl(option);
        int editBytes = (material ? 2 : translation ? 1 : 4) * 4 * sizeof(float);
        int samples = device is null || material ? 11 : 7;
        int warmCycles = device is null || material ? 8 : 2;
        Console.WriteLine(option);
        object owner = new();
        bool offset = option == "--transform-offset";
        using Mesh mesh = device is null ? new Triangle(owner, offset) : device.CreateMesh(Vertices, [0, 1, 2], pickable: false);
        foreach (bool sorted in new[] { true, false })
        {
            using RenderTarget target = device is null ? new Recorder(owner) : device.CreateTarget();
            var gpu = target as GpuTarget;
            var (scene, frames, colors, rotations, partScale, camera) = PrepareSelection(option, mesh, target, sorted, cull);
            device?.WaitIdle();
            long world = scene.WorldUpdates;
            var times = new double[samples];
            var submit = new double[samples];
            var writes = new double[samples];
            long ranges = 0, bytes = 0;
            int phase = 0;
            var warmup = Stopwatch.StartNew();
            for (int sample = -warmCycles; sample < samples; ++sample)
            {
                long initial = GC.GetAllocatedBytesForCurrentThread(), storage = scene.StorageBytes;
                long copies = gpu?.InstanceRanges ?? 0, transferred = gpu?.InstanceBytes ?? 0;
                long encoded = gpu?.InstancesEncoded ?? 0, uploads = gpu?.InstanceUploads ?? 0;
                long writeTicks = 0;
                long start = Stopwatch.GetTimestamp();
                foreach (var order in frames)
                {
                    ++phase;
                    long writing = Stopwatch.GetTimestamp();
                    foreach (ref readonly var pick in order.AsSpan())
                    {
                        int step = (pick.Index + phase) % Finishes;
                        if (material)
                        {
                            var node = pick.Node;
                            node.Material = colors[step];
                        }
                        else SetPose(pick, step, rotations, partScale, translation);
                    }
                    writeTicks += Stopwatch.GetTimestamp() - writing;
                    Draw(target, scene, camera, culling: cull);
                    if (target.CommandsVisited != Visible || target.VisibleParts != Parts || target.BoundsVisited != (cull ? Visible : 0))
                        throw new InvalidOperationException("Changing subset replay failed.");
                }
                long sent = Stopwatch.GetTimestamp();
                device?.WaitIdle();
                long done = Stopwatch.GetTimestamp();
                if (sample < 0)
                {
                    // CPU samples can finish before tiered compilation settles.
                    if (device is null && !material && sample == -1 && warmup.ElapsedMilliseconds < 750)
                        sample -= warmCycles;
                    continue;
                }
                if (GC.GetAllocatedBytesForCurrentThread() != initial || scene.StorageBytes != storage ||
                    scene.WorldUpdates - world != (material ? 0L : (long)phase * Visible) || target.Snapshots != 1)
                    throw new InvalidOperationException("Changing subset allocated or rebuilt scene data.");
                if (gpu is not null)
                {
                    if (gpu.InstancesEncoded - encoded != Visible * Selections || gpu.InstanceUploads - uploads != Selections ||
                        gpu.DrawCalls != 1) throw new InvalidOperationException("Unexpected GPU records or passes.");
                    if (!compare && (gpu.InstanceRanges - copies != Selections ||
                        gpu.InstanceBytes - transferred != (long)Selections * Visible * editBytes))
                        throw new InvalidOperationException("Expected one compact upload per changing selection.");
                    ranges += gpu.InstanceRanges - copies;
                    bytes += gpu.InstanceBytes - transferred;
                }
                double scale = 1e6 / Stopwatch.Frequency / Selections;
                times[sample] = (done - start) * scale;
                submit[sample] = (sent - start) * scale;
                writes[sample] = writeTicks * scale;
            }
            // Force the same draw and composite workload without editing any instance.
            // This control includes submission and completion, not isolated GPU timing.
            if (gpu is not null && !sorted)
            {
                long uploaded = gpu.InstanceBytes;
                var controls = new double[samples];
                for (int sample = -1; sample < samples; ++sample)
                {
                    long start = Stopwatch.GetTimestamp(), passes = gpu.PassCount;
                    for (int i = 0; i < Selections; ++i)
                    {
                        using var view = gpu.Begin(800, 480, camera, (i & 1) == 0 ? Vector4.Zero : Vector4.UnitW, culling: cull);
                        view.Draw(scene);
                    }
                    device!.WaitIdle();
                    long end = Stopwatch.GetTimestamp();
                    if (gpu.InstanceBytes != uploaded || gpu.PassCount - passes != Selections)
                        throw new InvalidOperationException("Invalid redraw control.");
                    if (sample >= 0) controls[sample] = (end - start) * 1e6 / Stopwatch.Frequency / Selections;
                }
                Array.Sort(controls);
                Console.WriteLine($"{device!.Driver} Redraw, {controls[samples / 2]:F3} us, 0 bytes");
            }
            Array.Sort(times);
            Array.Sort(submit);
            Array.Sort(writes);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{device?.Driver ?? "CPU"} {(sorted ? "Ordered" : "Shuffled")}, {times[samples / 2]:F3} us, " +
                $"submit {submit[samples / 2]:F3} us, writes {writes[samples / 2]:F3} us, " +
                $"{(double)ranges / (samples * Selections):F2} ranges, {bytes / (samples * Selections)} bytes, 0 B GC"));
        }
    }

    private const int Selections = 32;

    private static (Scene, Picked[][], Material[], Quaternion[], Vector3, Matrix4x4) PrepareSelection(
        string option, Mesh mesh, RenderTarget target, bool sorted, bool cull)
    {
        var scene = new Scene(Parts);
        var nodes = new SceneNode[Parts];
        var colors = new Material[Finishes];
        for (int i = 0; i < colors.Length; ++i) colors[i] = Paint(i, Finishes);
        var rotations = new Quaternion[Finishes];
        for (int i = 0; i < rotations.Length; ++i)
            rotations[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * MathF.Tau / Finishes);
        var partScale = new Vector3(1.1f, 0.8f, 1);
        for (int i = 0; i < Parts; ++i)
            nodes[i] = scene.Add(mesh).Position(i % Columns, i / Columns, 0).Material(colors[i % Finishes]);

        // An independent sample without replacement each frame. Sorting changes
        // only traversal, never which part receives which finish.
        var random = new Random(1234);
        var indices = Enumerable.Range(0, Parts).ToArray();
        var frames = new Picked[Selections][];
        for (int k = 0; k < Selections; ++k)
        {
            random.Shuffle(indices);
            var order = frames[k] = new Picked[Visible];
            for (int j = 0; j < Visible; ++j) order[j] = new(nodes[indices[j]], indices[j]);
            if (sorted) Array.Sort(order, static (a, b) => a.Index.CompareTo(b.Index));
        }

        const int rows = Parts / Columns;
        var camera = Matrix4x4.CreateTranslation(-(Columns - 1) / 2f, -(rows - 1) / 2f, 0.5f) *
            Matrix4x4.CreateScale(2f / Columns, 2f / rows, 1);
        // Use a Z-offset mesh whose local box misses the pivot. Match its
        // projected depth to the primary case, including the first frame.
        if (option == "--transform-offset") camera.M43 -= Triangle.Depth;
        if (option == "--transform-hidden") camera.M41 -= 3;
        if (option == "--transform-partial") camera.M41 -= 1;
        Draw(target, scene, camera, culling: cull);
        return (scene, frames, colors, rotations, partScale, camera);
    }

    // The runner owns the fixture until disposal. Only BCL value types cross
    // load contexts. Creation and disposal are outside all measured blocks.
    internal static IEnumerator<PoseBlock> PoseBlocks(string option)
    {
        object owner = new();
        using var mesh = new Triangle(owner, option == "--transform-offset");
        using var target = new Recorder(owner);
        bool translation = option is "--position-changing" or "--position-culled";
        bool cull = option == "--transform-culled" || IsReplayControl(option);
        var (scene, shuffled, _, rotations, scale, camera) = PrepareSelection(option, mesh, target, false, cull);
        int expected = option switch
        {
            "--transform-hidden" => 0,
            "--transform-partial" => Parts / 2,
            _ => Parts,
        };
        var visits = new int[shuffled.Length];
        for (int i = 0; i < visits.Length; ++i)
            visits[i] = expected == Parts ? Visible : expected == 0 ? 0 :
                shuffled[i].Count(p => p.Index % Columns >= Columns / 2);
        var ordered = Array.ConvertAll(shuffled, static frame => frame.OrderBy(p => p.Index).ToArray());
        long world = scene.WorldUpdates;
        int phase = 0;
        for (int block = 0; ; ++block)
        {
            // Every order sees each phase of the animation equally often.
            int order = (block ^ (block >> 1) ^ (block >> 3)) & 1;
            var frames = order == 0 ? ordered : shuffled;
            long initial = GC.GetAllocatedBytesForCurrentThread(), storage = scene.StorageBytes;
            long writes = 0, resolve = 0;
            long start = Stopwatch.GetTimestamp();
            int frameIndex = 0;
            foreach (var frame in frames)
            {
                ++phase;
                long begin = Stopwatch.GetTimestamp();
                foreach (ref readonly var pick in frame.AsSpan())
                {
                    int step = (pick.Index + phase) % Finishes;
                    SetPose(pick, step, rotations, scale, translation);
                }
                long end = Stopwatch.GetTimestamp();
                // Force the pending world batch without asking the panel to draw yet.
                _ = frame[0].Node.WorldMatrix;
                resolve += Stopwatch.GetTimestamp() - end;
                writes += end - begin;
                Draw(target, scene, camera, culling: cull);
                if (target.CommandsVisited != visits[frameIndex++] || target.VisibleParts != expected ||
                    target.BoundsVisited != (cull ? Visible : 0))
                    throw new InvalidOperationException("Unexpected pose replay.");
            }
            long total = Stopwatch.GetTimestamp() - start;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - initial;
            if (block >= 32 && (allocated != 0 || scene.StorageBytes != storage ||
                scene.WorldUpdates - world != (long)phase * Visible || target.Snapshots != 1))
                throw new InvalidOperationException($"{option} block {block}: {allocated} B, storage delta {scene.StorageBytes - storage}, " +
                    $"world delta {scene.WorldUpdates - world - (long)phase * Visible}, snapshots {target.Snapshots}.");
            double us = 1e6 / Stopwatch.Frequency / frames.Length;
            yield return (order, total * us, writes * us, resolve * us, (total - writes - resolve) * us);
        }
    }

    private static void Paired(string option)
    {
        const int pairs = 16;
        var timings = new double[2, 4, pairs];
        using var blocks = option == "--position-rotating" ? RotatingPositions() : PoseBlocks(option);
        var warmup = Stopwatch.StartNew();
        for (int pair = -pairs; pair < pairs; ++pair)
        {
            for (int pass = 0; pass < 2; ++pass)
            {
                blocks.MoveNext();
                if (pair < 0) continue;
                var (order, total, writes, resolve, replay) = blocks.Current;
                timings[order, 0, pair] = total;
                timings[order, 1, pair] = writes;
                timings[order, 2, pair] = resolve;
                timings[order, 3, pair] = replay;
            }
            if (pair == -1 && warmup.ElapsedMilliseconds < 750) pair -= pairs;
        }
        for (int order = 0; order < 2; ++order)
        {
            double Median(int column)
            {
                var values = new double[pairs];
                for (int i = 0; i < pairs; ++i) values[i] = timings[order, column, i];
                Array.Sort(values);
                return (values[pairs / 2 - 1] + values[pairs / 2]) / 2;
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"CPU {(order == 0 ? "Ordered" : "Shuffled")}, {Median(0):F3} us, writes {Median(1):F3} us, " +
                $"resolve {Median(2):F3} us, replay {Median(3):F3} us, 0 B GC"));
        }
    }

    private static void SetPose(in Picked pick, int step, Quaternion[] rotations, Vector3 scale, bool translation)
    {
        var node = pick.Node;
        var p = new Vector3(pick.Index % Columns, pick.Index / Columns, (step + 0.5f) / Finishes - 0.5f);
        if (translation) node.Position = p;
        else node.Transform = new Transform(p, rotations[step], scale);
    }
}
