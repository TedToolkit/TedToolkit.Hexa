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

if (args is [var workloadName, "--interleave", var older, var baseline] &&
    (AssemblyCost.IsReplayControl(workloadName) || AssemblyCost.IsSelection(workloadName) && workloadName != "--material-changing"))
{
    AssemblyCost.Interleave(workloadName, older, baseline);
    return;
}

if ((args is [_] or [_, "--compare"]) &&
    args[0] is "--material-batch" or "--material-locality" or "--material-spread" or
        "--material-spread-profile" or "--material-spread-all")
{
    AssemblyCost.MaterialBatches(compare: args.Length == 2,
        profile: args[0] is "--material-locality" or "--material-spread-profile",
        spread: args[0].StartsWith("--material-spread", StringComparison.Ordinal),
        allVisible: args[0] == "--material-spread-all");
    return;
}

if (args is [var scenario, "--paired"] && (scenario == "--position-rotating" || AssemblyCost.IsReplayControl(scenario) ||
    AssemblyCost.IsSelection(scenario) && scenario != "--material-changing"))
{
    AssemblyCost.ChangingSelection(scenario, paired: true);
    return;
}

if (args is [var changes] && AssemblyCost.IsSelection(changes))
{
    AssemblyCost.ChangingSelection(changes);
    return;
}

if (args is ["--materials" or "--material-cost"])
{
    AssemblyCost.Materials(args[0] == "--material-cost");
    return;
}

if (args is ["--density"])
{
    AssemblyCost.Density();
    return;
}

if (args is ["--assembly"])
{
    AssemblyCost.Run();
    return;
}

if (args is ["--cpu"])
{
    Submission.Run();
    return;
}

if (!SDL.Init((uint)SDLInitFlags.Video)) throw new InvalidOperationException(SDL.GetErrorS());
try
{
    using var device = new GpuDevice(driver: args.FirstOrDefault());
    if ((args is [_, _] or [_, _, "--compare"]) && AssemblyCost.IsSelection(args[1]))
    {
        AssemblyCost.ChangingSelection(args[1], device, compare: args.Length == 3);
        return;
    }
    using var target = device.CreateTarget();
    using var body = TurnedPart.Create(device, Sides, [
        new(0.42f, -0.12f), new(0.42f, 0.12f), new(0.22f, 0.12f), new(0.22f, -0.12f)]);
    using var textured = TurnedPart.Create(device, Sides, [
        new(0.42f, -0.12f), new(0.42f, 0.12f), new(0.22f, 0.12f), new(0.22f, -0.12f)], textured: true);
    var path = Path.Combine(AppContext.BaseDirectory, "Studio");
    using var environment = device.LoadEnvironment(path);
    using var maps = device.LoadMaps(Path.Combine(path, "paint.png"), Path.Combine(path, "normal.png"), Path.Combine(path, "orm.png"));
    device.WaitIdle();
    var instances = new Matrix4x4[Columns * Rows];
    for (var i = 0; i < instances.Length; i++)
        instances[i] = Matrix4x4.CreateRotationX(MathF.PI / 4) *
            Matrix4x4.CreateTranslation(i % Columns - (Columns - 1) / 2f, i / Columns - (Rows - 1) / 2f, 0);

    Console.WriteLine($"{device.Driver} {Width}x{Height}, {2 * Sides * ProfileSegments} triangles per part, " +
        $"{device.UploadCount} initial uploads, {device.UploadedBytes} bytes, {body.PickBytes} CPU pick bytes per mesh.");
    foreach (var count in new[] { 1, instances.Length })
    foreach (var mode in Enum.GetValues<Motion>())
    {
        if (count == 1 && mode is Motion.Visibility or Motion.Material or Motion.Selection or Motion.Joint or Motion.Hover or Motion.Textured or Motion.Sparse) continue;
        var physical = mode is Motion.Physical or Motion.Material;
        var cached = mode is Motion.Static or Motion.Scene or Motion.Hover;
        var metal = Material.Metal(new Vector3(0.9f, 0.6f, 0.3f));
        var matte = Material.Metal(metal.BaseColor, 0.65f);
        var fill = Light.Point(new Vector3(2, 1, 2), new Vector3(0.7f, 0.8f, 1), 4, 6);
        var tracked = new Scene();
        if (mode == Motion.Scene) tracked.Lights.Add(fill);
        var nodes = new SceneNode[count];
        var joint = tracked.Group();
        var useMaps = mode == Motion.Textured;
        var lights = Lighting.Studio with { EnvironmentMap = useMaps ? environment : null };
        for (int i = 0; i < count; i++)
        {
            nodes[i] = (i == 0 ? joint.Add(useMaps ? textured : body) : tracked.Add(useMaps ? textured : body))
                .Material(useMaps ? metal.WithMaps(maps) : metal);
            nodes[i].Transform = Transform.Identity.RotateX(MathF.PI / 4) with { Position = instances[i].Translation };
        }
        double update = 0, uniforms = 0, encodes = 0, ranges = 0;
        var camera = new OrbitCamera { Distance = 5 };
        var timings = new double[Samples];
        var iterations = cached ? Frames * 64 : Frames;
        var warmup = Stopwatch.StartNew();
        for (var batch = -1; batch < Samples;)
        {
            var startEncodes = target.InstancesEncoded;
            var startRanges = target.InstanceRanges;
            var uploaded = target.InstanceBytes;
            var constants = target.UniformBytes;
            var composites = target.CompositeCount;
            var passes = target.PassCount;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var frame = 0; frame < iterations; frame++)
            {
                if (mode is Motion.Camera or Motion.Physical or Motion.Textured) camera.Yaw = MathF.Sin(frame * MathF.Tau / iterations) * 0.25f;
                var visible = mode == Motion.Visibility ? count - frame % 2 : count;
                using var view = target.Begin(Width, Height, camera.Project((float)Width / Height), Vector4.UnitW,
                    lights, new PanelPointer(new((float)frame / iterations, 0.5f), false), culling: false);
                if (mode is Motion.Scene or Motion.Selection or Motion.Hover or Motion.Joint or Motion.Textured or Motion.Sparse)
                {
                    if (mode == Motion.Hover) _ = view.Pick(tracked);
                    if (mode == Motion.Joint) joint.Position(0, 0, (frame & 1) * 0.2f);
                    if (mode == Motion.Sparse)
                    {
                        nodes[0].Material = nodes[^1].Material = (frame & 1) == 0 ? metal : matte;
                    }
                    view.Draw(tracked);
                    if (mode == Motion.Selection) view.Outline(nodes[frame % count]).Draw();
                    continue;
                }
                if (physical) view.Light(fill);
                var surface = mode == Motion.Material && (frame & 1) != 0 ? matte : metal;
                for (var i = 0; i < visible; i++)
                {
                    var part = view.Mesh(body).Transform(instances[i]);
                    if (physical) part.Material(surface).Draw();
                    else part.Color(Vector4.One).Draw();
                }
            }
            if (!cached) device.WaitIdle();
            var ticks = Stopwatch.GetTimestamp() - start;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (batch < 0)
            {
                device.WaitIdle();
                if (warmup.Elapsed >= TimeSpan.FromSeconds(1)) batch = 0;
                continue;
            }
            var expected = cached || mode == Motion.Selection ? 0 : iterations;
            encodes = (target.InstancesEncoded - startEncodes) / (double)iterations;
            ranges = (target.InstanceRanges - startRanges) / (double)iterations;
            uniforms = (target.UniformBytes - constants) / (double)iterations;
            update = (target.InstanceBytes - uploaded) / (double)iterations;
            if (target.CompositeCount - composites != (cached ? 0 : iterations) || target.DrawCalls != 1 ||
                (mode == Motion.Joint && (update != 128 || encodes != 1 || ranges != 1)) ||
                (mode == Motion.Visibility && (update != 64 || encodes != 0.5 || ranges != 0.5)) ||
                (mode == Motion.Sparse && (update != 256 || encodes != 2 || ranges != 2)) ||
                (mode is Motion.Scene or Motion.Selection or Motion.Hover or Motion.Textured && target.CommandsVisited != 0) ||
                (mode is Motion.Camera or Motion.Physical or Motion.Textured or Motion.Selection && update != 0))
                throw new InvalidOperationException($"Unexpected batching in {mode} with {update} bytes.");
            if (target.PassCount - passes != expected || device.UploadCount != 2 || bytes != 0)
                throw new InvalidOperationException($"Unexpected passes, uploads or allocation in {mode}.");
            timings[batch++] = ticks * 1e6 / Stopwatch.Frequency / iterations;
        }
        Array.Sort(timings);
        Console.WriteLine($"{mode,-11} {count,2} instances {timings[Samples / 2],8:F3} us/frame, 0 B GC, {update} instance bytes, {uniforms} uniform bytes, {encodes} encodes, {ranges} ranges, {target.DrawCalls} draw/main pass, 0 mesh reuploads");
    }
    AssemblyCost.RunGpu(device);
}
finally { SDL.Quit(); }

enum Motion { Static, Scene, Camera, Visibility, Physical, Material, Hover, Selection, Joint, Textured, Sparse }
