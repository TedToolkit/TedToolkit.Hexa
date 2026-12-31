using System.Diagnostics;
using System.Numerics;
using Hexa.NET.SDL3;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;
using TedToolkit.Hexa.UI.Gallery;

const int Width = 800, Height = 480;
const int Samples = 9;
const int Frames = 128;
const int Columns = 6, Rows = 3;
const int Sides = 128;
const int ProfileSegments = 4;

if (!SDL.Init((uint)SDLInitFlags.Video)) throw new InvalidOperationException(SDL.GetErrorS());
try
{
    using var device = new GpuDevice(driver: args.FirstOrDefault());
    using var target = device.CreateTarget();
    using var body = TurnedPart.Create(device, Sides, [
        new(0.42f, -0.12f), new(0.42f, 0.12f), new(0.22f, 0.12f), new(0.22f, -0.12f)]);
    device.WaitIdle();
    var instances = new Matrix4x4[Columns * Rows];
    for (var i = 0; i < instances.Length; i++)
        instances[i] = Matrix4x4.CreateRotationX(MathF.PI / 4) *
            Matrix4x4.CreateTranslation(i % Columns - (Columns - 1) / 2f, i / Columns - (Rows - 1) / 2f, 0);

    Console.WriteLine($"{device.Driver} {Width}x{Height}, {2 * Sides * ProfileSegments} triangles per part, " +
        $"{device.UploadCount} initial upload, {device.UploadedBytes} bytes.");
    foreach (var count in new[] { 1, instances.Length })
    foreach (var mode in new[] { Motion.Static, Motion.Camera, Motion.Visibility })
    {
        if (count == 1 && mode == Motion.Visibility) continue;
        var camera = new OrbitCamera { Distance = 5 };
        var timings = new double[Samples];
        var iterations = mode == Motion.Static ? Frames * 64 : Frames;
        var warmup = Stopwatch.StartNew();
        for (var batch = -1; batch < Samples;)
        {
            var passes = target.PassCount;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var frame = 0; frame < iterations; frame++)
            {
                if (mode == Motion.Camera) camera.Yaw = MathF.Sin(frame * MathF.Tau / iterations) * 0.25f;
                var visible = mode == Motion.Visibility ? count - frame % 2 : count;
                using var view = target.Begin(Width, Height, camera.Project((float)Width / Height), Vector4.UnitW);
                for (var i = 0; i < visible; i++)
                    view.Mesh(body).Transform(instances[i]).Color(Vector4.One).Draw();
            }
            if (mode != Motion.Static) device.WaitIdle();
            var ticks = Stopwatch.GetTimestamp() - start;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (batch < 0)
            {
                device.WaitIdle();
                if (warmup.Elapsed >= TimeSpan.FromSeconds(1)) batch = 0;
                continue;
            }
            var expected = mode == Motion.Static ? 0 : iterations;
            if (target.PassCount - passes != expected || device.UploadCount != 1 || bytes != 0)
                throw new InvalidOperationException($"Unexpected passes, uploads or allocation in {mode}.");
            timings[batch++] = ticks * 1e6 / Stopwatch.Frequency / iterations;
        }
        Array.Sort(timings);
        Console.WriteLine($"{mode,-11} {count,2} instances {timings[Samples / 2],8:F3} us/frame, 0 B, 0 reuploads");
    }
}
finally { SDL.Quit(); }

enum Motion { Static, Camera, Visibility }
