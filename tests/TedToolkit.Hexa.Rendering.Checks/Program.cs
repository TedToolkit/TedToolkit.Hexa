using System.Numerics;
using System.Runtime.CompilerServices;
using TedToolkit.Hexa.Rendering;

Check(Unsafe.SizeOf<Vertex>() == 24);
Vertex[] triangle = [new(new(-0.8f, -0.8f, 0.5f), Vector3.UnitZ),
    new(new(0.8f, -0.8f, 0.5f), Vector3.UnitZ), new(new(0, 0.8f, 0.5f), Vector3.UnitZ)];
uint[] indices = [0, 1, 2];
Mesh.Validate(triangle, indices);
Reject<ArgumentException>(() => Mesh.Validate(triangle, [0, 1]));
Reject<ArgumentOutOfRangeException>(() => Mesh.Validate(triangle, [0, 1, 3]));
Reject<ArgumentException>(() => Mesh.Validate([default], [0, 0, 0]));

var device = new object();
using var body = new TestMesh(device);
using var other = new TestMesh(device);
using var panel = new TestTarget(device);
var identity = Matrix4x4.Identity;
var transform = Matrix4x4.CreateTranslation(Vector3.UnitX);
var color = Vector4.One;

void Submit(Mesh a, Mesh b, int count = 2, int width = 256)
{
    using var view = panel.Begin(width, 256, identity, Vector4.Zero);
    if (count > 0) view.Mesh(a).Draw();
    if (count > 1) view.Mesh(b).Transform(transform).Color(color).Draw();
}

Submit(body, body);
Check(panel.PassCount == 1 && panel.Count == 2);
Submit(body, body);
Check(panel.PassCount == 1);
Submit(body, other);
Submit(other, body);
color = Vector4.UnitX;
Submit(other, body);
transform = Matrix4x4.Identity;
Submit(other, body);
Submit(other, body, 1);
Submit(other, body, 0);
Check(panel.PassCount == 7 && panel.Count == 0);
Submit(other, body, 0, 512);
Check(panel.PassCount == 8 && panel.Resizes == 2);
var first = panel.Begin(512, 256, identity, Vector4.One);
var stale = first.Mesh(body);
first.Dispose();
using (var next = panel.Begin(512, 256, identity, Vector4.One))
{
    first.Dispose();
    var rejected = false;
    try { stale.Draw(); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected);
    next.Mesh(other).Draw();
}
Check(panel.PassCount == 10);
using var foreign = new TestMesh(new object());
Reject<ArgumentException>(() => Submit(foreign, body));
foreign.Dispose();
foreign.Dispose();
Reject<ObjectDisposedException>(() => Submit(foreign, body));
Check(foreign.Releases == 1);
default(RenderFrame).Mesh(foreign).Draw();

var camera = new OrbitCamera();
var previous = camera.Project(1);
Check(MathF.Abs(camera.Project(0.5f).M11 - previous.M11) < 1e-5f);
camera.Orbit(new Vector2(1, 2), 0.1f);
Check(previous != camera.Project(1) && float.IsFinite(camera.Project(1).M22));
camera.Orthographic = true;
Check(camera.Project(1).M44 == 1);
for (var step = -128; step < 1024; step++)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    using (var view = panel.Begin(512, 256, camera.Project(2), Vector4.One))
        for (var i = 0; i < 128; i++)
            view.Mesh(body).Transform(Matrix4x4.CreateTranslation(i, 0, 0)).Color(color).Draw();
    camera.Orbit(new Vector2(0.01f, 0), 0);
    if (step >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
}
Console.WriteLine("Mesh validation, identity, removal, resize and scope copies passed. 128 instances x 1024 frames at 0 B.");
if (args is ["--gpu", var driver]) GpuChecks.Run(driver, triangle, indices);
else if (args.Length != 0) throw new ArgumentException("Expected --gpu <driver> or no options.");

static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
{
    if (!ok) throw new InvalidOperationException(expression);
}

static void Reject<T>(Action run) where T : Exception
{
    try { run(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T)}.");
}

sealed class TestMesh(object device) : Mesh(device)
{
    internal int Releases;
    protected override void Release() => Releases++;
}

sealed class TestTarget(object device) : RenderTarget(device)
{
    internal int Resizes, Count;
    protected override void Resize(int width, int height) => Resizes++;
    protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
        => Count = draws.Length;
    protected override void Release() { }
}
