using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using TedToolkit.Hexa.Rendering;

// Same geometry, material and matrices on every path. No GPU or presentation work.
internal static class Submission
{
    private sealed class Triangle : Mesh
    {
        internal Triangle(object owner) : base(owner) => EnablePicking([
            new(new(-0.4f, -0.4f, 0), Vector3.UnitZ), new(new(0.4f, -0.4f, 0), Vector3.UnitZ),
            new(new(0, 0.4f, 0), Vector3.UnitZ)], [0, 1, 2]);
        protected override void Release() { }
    }

    private sealed class Recorder(object owner) : RenderTarget(owner)
    {
        protected override void Resize(int width, int height) { }
        protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws) { }
        protected override void Release() { }
    }

    private enum Path { Span, Inline, Fluent, Borrowed, Tracked, Selected, Pick, Move, MovePick }

    // Keep the workload outside the timing loop so Tier 1 can optimize each
    // declaration without inheriting the timing harness's stack temporaries.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Fluent(scoped in RenderFrame view, ReadOnlySpan<MeshDraw> draws)
    {
        foreach (ref readonly var item in draws)
            view.Mesh(item.Mesh).Transform(item.Transform).Material(item.Material).Draw();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Borrowed(scoped in RenderFrame view, ReadOnlySpan<MeshDraw> draws)
    {
        foreach (ref readonly var item in draws)
            view.Mesh(item.Mesh).Material(item.Material).Draw(item.Transform);
    }

    internal static void Run()
    {
        Console.WriteLine($"MeshBuilder {Unsafe.SizeOf<MeshBuilder>()}, MeshDraw {Unsafe.SizeOf<MeshDraw>()}, " +
            $"Transform {Unsafe.SizeOf<Transform>()}, SceneNode {Unsafe.SizeOf<SceneNode>()} bytes");
        var owner = new object();
        using var mesh = new Triangle(owner);
        foreach (var count in new[] { 18, 1024, 10000 })
        {
            var scene = new Scene();
            var surface = Material.Paint(Vector3.One);
            var draws = new MeshDraw[count];
            var joint = scene.Group();
            var leaf = joint.Add(mesh).Material(surface);
            for (int i = 0; i < count; ++i)
            {
                draws[i] = new(mesh, Matrix4x4.CreateTranslation(i, 0, 0), surface);
                if (i > 0) scene.Add(mesh).Position(i, 0, 0).Material(surface);
            }
            foreach (var mode in Enum.GetValues<Path>())
            {
                using var target = new Recorder(owner);
                joint.Position(0, 0, 0);
                var iterations = mode is Path.Tracked or Path.Selected or Path.Pick or Path.Move or Path.MovePick
                    ? 4096 : Math.Max(128, 100_000 / count) & ~1;
                var times = new double[9];
                var warm = Stopwatch.StartNew();
                for (int batch = -1; batch < times.Length;)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int j = 0; j < iterations; j++)
                    {
                        using var view = target.Begin(800, 480, Matrix4x4.Identity, Vector4.One, culling: false);
                        if (mode == Path.Span) view.Draw(draws);
                        else if (mode == Path.Inline)
                        {
                            foreach (ref readonly var item in draws.AsSpan())
                                view.Mesh(item.Mesh).Transform(item.Transform).Material(item.Material).Draw();
                        }
                        else if (mode == Path.Fluent) Fluent(view, draws);
                        else if (mode == Path.Borrowed) Borrowed(view, draws);
                        else
                        {
                            if (mode is Path.Move or Path.MovePick) joint.Position(0, 0, (j & 1) * 0.1f);
                            if (mode is Path.Pick or Path.MovePick &&
                                scene.Pick(Vector3.UnitZ, -Vector3.UnitZ)?.Node != leaf)
                                throw new InvalidOperationException("Missed the moving triangle.");
                            view.Draw(scene);
                            if (mode == Path.Selected) view.Outline(leaf).Draw();
                        }
                    }
                    long ticks = Stopwatch.GetTimestamp() - start;
                    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (batch < 0)
                    {
                        if (warm.ElapsedMilliseconds >= 300) batch = 0;
                        continue;
                    }
                    int expected = mode switch
                    {
                        Path.Span or Path.Inline or Path.Fluent or Path.Borrowed => count,
                        Path.Move or Path.MovePick => 1,
                        _ => 0,
                    };
                    if (target.CommandsVisited != expected || target.Snapshots > 1)
                        throw new InvalidOperationException($"Unexpected command work in {mode}.");
                    if (bytes != 0) throw new InvalidOperationException($"{mode} allocated {bytes} B.");
                    times[batch++] = ticks * 1e6 / Stopwatch.Frequency / iterations;
                }
                Array.Sort(times);
                Console.WriteLine($"{count,5} {mode,-10} {times[times.Length / 2],9:F3} us, 0 B, {target.CommandsVisited} commands visited");
            }
        }
    }
}
