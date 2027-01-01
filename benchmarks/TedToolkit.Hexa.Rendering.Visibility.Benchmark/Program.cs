using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

// Isolate production kernels from submission. Keep their inputs and results
// live. Times include their own traversal costs and are not additive.
const int parts = 100_000, columns = 400, rows = parts / columns;
const int edits = 4096, frames = 32, samples = 15;
using var mesh = new Triangle();
var scene = new Scene(parts);
for (int i = 0; i < parts; ++i)
{
    var node = scene.Add(mesh);
    node.Transform = new(new(i % columns, i / columns, 0), Quaternion.CreateFromAxisAngle(
        Vector3.UnitZ, (i % 256) * MathF.Tau / 256), new(1.1f, 0.8f, 1));
}
scene.Resolve();
var camera = Matrix4x4.CreateTranslation(-(columns - 1) / 2f, -(rows - 1) / 2f, 0.5f) *
    Matrix4x4.CreateScale(2f / columns, 2f / rows, 1);
var frustum = new Frustum(camera);
var random = new Random(1234);
var slots = Enumerable.Range(1, parts).ToArray();
var selected = new int[edits * frames];
var boxes = new Bounds[selected.Length];
for (int i = 0; i < frames; ++i)
{
    random.Shuffle(slots);
    Array.Copy(slots, 0, selected, i * edits, edits);
    Array.Sort(selected, i * edits, edits);
}
var timings = new double[4, samples];
var warmup = Stopwatch.StartNew();
for (int round = -samples; round < samples; ++round)
{
    for (int pass = 0; pass < 4; ++pass)
    {
        int kernel = (pass + Math.Max(0, round)) % 4;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        int visible = 0;
        switch (kernel)
        {
            case 0:
                for (int i = 0; i < selected.Length; ++i)
                    boxes[i] = scene.WorldBounds(selected[i], mesh.Box);
                break;
            case 1:
                foreach (ref readonly var box in boxes.AsSpan())
                    if (frustum.Classify(box) != Frustum.Relation.Outside) ++visible;
                break;
            case 2:
                foreach (int slot in selected)
                    if (frustum.Classify(scene.WorldBounds(slot, mesh.Box)) != Frustum.Relation.Outside) ++visible;
                break;
            case 3:
                foreach (int slot in selected)
                    if (frustum.Contains(scene.WorldCenter(slot, mesh.Center))) ++visible;
                break;
        }
        long elapsed = Stopwatch.GetTimestamp() - start;
        if (kernel != 0 && visible != selected.Length) throw new InvalidOperationException("Visibility mismatch.");
        if (round < 0) continue;
        if (GC.GetAllocatedBytesForCurrentThread() != bytes) throw new InvalidOperationException("Allocation.");
        timings[kernel, round] = elapsed * 1e6 / Stopwatch.Frequency / frames;
    }
    if (round == -1 && warmup.ElapsedMilliseconds < 750) round -= samples;
}
string[] names = ["world-bounds", "classify-precomputed", "bounds-and-classify", "center-inside"];
Console.WriteLine("sample,kernel,us_per_4096,allocated_bytes");
for (int i = 0; i < samples; ++i)
for (int k = 0; k < names.Length; ++k)
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i + 1},{names[k]},{timings[k, i]:F3},0"));

sealed class Triangle : Mesh
{
    internal Triangle() : base(new object()) => SetBounds([
        new(new(-0.25f, -0.25f, 0), Vector3.UnitZ),
        new(new(0.25f, -0.25f, 0), Vector3.UnitZ),
        new(new(0, 0.25f, 0), Vector3.UnitZ)]);
    protected override void Release() { }
}
