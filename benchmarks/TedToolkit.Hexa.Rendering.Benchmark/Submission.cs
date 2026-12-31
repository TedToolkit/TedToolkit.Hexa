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

    private enum Path { Span, Fluent, Tracked, Selected, Pick, Move, MovePick }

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
                if (i > 0) scene.Add(mesh).At(i, 0, 0).Material(surface);
            }
            var iterations = Math.Max(16, 100_000 / count) & ~1;
            foreach (var mode in Enum.GetValues<Path>())
            {
                using var target = new Recorder(owner);
                joint.At(0, 0, 0);
                var times = new double[9];
                var warm = Stopwatch.StartNew();
                for (int batch = -1; batch < times.Length;)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int j = 0; j < iterations; j++)
                    {
                        using var view = target.Begin(800, 480, Matrix4x4.Identity, Vector4.One);
                        if (mode == Path.Span) view.Draw(draws);
                        else if (mode == Path.Fluent)
                        {
                            foreach (ref readonly var item in draws.AsSpan())
                                view.Mesh(item.Mesh).Transform(item.Transform).Material(item.Surface).Draw();
                        }
                        else
                        {
                            if (mode is Path.Move or Path.MovePick) joint.At(0, 0, (j & 1) * 0.1f);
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
                    if (bytes != 0) throw new InvalidOperationException($"{mode} allocated {bytes} B.");
                    times[batch++] = ticks * 1e6 / Stopwatch.Frequency / iterations;
                }
                Array.Sort(times);
                Console.WriteLine($"{count,5} {mode,-10} {times[times.Length / 2],9:F3} us, 0 B");
            }
        }
    }
}
