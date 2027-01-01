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
StorageChecks.Run(device, triangle, indices);
MaterialChecks.Run(device, triangle, indices);
FrustumChecks.Run(device);
CameraChecks.Run(device, triangle, indices);
SelectionChecks.Run(device, triangle, indices);
FaceChecks.Run(device);
VerifyHierarchy(device, triangle, indices);
VerifyUpdates(device, triangle, indices);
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

Check(Unsafe.SizeOf<Light>() == 32);
Reject<ArgumentOutOfRangeException>(() => Material.Metal(Vector3.One, float.NaN));
Reject<ArgumentOutOfRangeException>(() => Light.Directional(Vector3.Zero, Vector3.One, 1));
Reject<ArgumentOutOfRangeException>(() => Light.Point(Vector3.Zero, Vector3.One, 1, 0));
var emitter = Light.Point(Vector3.One, Vector3.One, 1, 2);
var group = new Scene();
var part = group.Add(body).Material(Material.Paint(Vector3.One));
group.Lights.Add(emitter);
var startPasses = panel.PassCount;
for (var i = -128; i < 1024; i++)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    using (var frame = panel.Begin(256, 256, identity, Vector4.Zero, Lighting.Custom))
        frame.Draw(group);
    if (i >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
}
Check(panel.PassCount == startPasses + 1);
group.Lights[0] = Light.Directional(Vector3.UnitY, Vector3.UnitX, 1);
using (var frame = panel.Begin(256, 256, identity, Vector4.Zero, Lighting.Custom))
    frame.Draw(group);
part.Material = Material.Metal(Vector3.One);
using (var frame = panel.Begin(256, 256, identity, Vector4.Zero, Lighting.Custom))
    frame.Draw(group);
Check(panel.PassCount == startPasses + 3);
Reject<InvalidOperationException>(() =>
{
    using var frame = panel.Begin(256, 256, identity, Vector4.Zero, Lighting.Custom);
    for (var i = 0; i <= RenderTarget.MaxLights; i++) frame.Light(emitter);
});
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

static void VerifyUpdates(object owner, Vertex[] vertices, uint[] elements)
{
    using var mesh = new TestMesh(owner);
    mesh.Index(vertices, elements);
    using var fast = new TestTarget(owner);
    using var slow = new TestTarget(owner);
    var scene = new Scene();
    var root = scene.Group();
    var branch = root.Group();
    var leaf = branch.Add(mesh).Position(Vector3.One).Scale(2).Rotation(Quaternion.Identity);
    var tail = root.Add(mesh).Position(4, 0, 0);
    for (int i = 0; i < 1024; i++) root.Add(mesh).Position(i + 5, 0, 0);
    Check(Unsafe.SizeOf<SceneNode>() <= 16 && Unsafe.SizeOf<MeshBuilder>() < Unsafe.SizeOf<Matrix4x4>());
    Check(leaf.Position == Vector3.One && leaf.Scale == new Vector3(2));
    void Draw(TestTarget target, SceneNode outline = default, bool extra = false)
    {
        using var frame = target.Begin(240, 128, Matrix4x4.Identity, Vector4.Zero, culling: false);
        frame.Draw(scene);
        if (extra) frame.Mesh(mesh).Draw(Transform.Identity.Translate(2, 0, 0));
        if (outline.IsAlive) frame.Outline(outline).Draw();
    }

    Draw(fast, leaf);
    Draw(slow);
    long world = scene.WorldUpdates;
    for (int i = 0; i < 1024; ++i)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Draw(fast, leaf);
        Check(fast.CommandsVisited == 0 && fast.PassCount == 1 && fast.Snapshots == 1);
        Check(GC.GetAllocatedBytesForCurrentThread() == before);
    }
    Check(world == scene.WorldUpdates);
    leaf.Material = Material.Metal(Vector3.One);
    Draw(fast);
    Check(scene.WorldUpdates == world && fast.CommandsVisited == 1 && fast.First.Material == leaf.Material);
    leaf.Transform = Transform.Identity;
    branch.Position = Vector3.UnitZ;
    Check(scene.Pick(new Vector3(0, 0, 2), -Vector3.UnitZ)?.Node == leaf);
    Draw(fast);
    Check(fast.First.Transform.Translation == Vector3.UnitZ && fast.CommandsVisited == 1);
    Check(scene.WorldUpdates - world == 2);
    Draw(slow);
    Check(slow.First == fast.First && slow.Snapshots == 1);
    for (int i = 0; i < 5000; i++)
    {
        leaf.Position = new(i, 0, 0);
        Draw(fast, leaf);
        Check(fast.CommandsVisited <= 1);
    }
    Draw(slow);
    Check(slow.First == fast.First && slow.Snapshots == 2);
    branch.Visible = false;
    Draw(fast, leaf, true);
    Check(fast.Count == 1026 && fast.Selection.First == 0);
    branch.Visible = true;
    Draw(fast, leaf, true);
    Check(fast.Count == 1027 && fast.Selection.First == 1026);
    tail.Reparent(branch);
    Draw(fast, branch);
    Check(fast.Count == 1026 && fast.Selection.Last - fast.Selection.First == 1);
    var saved = fast.Selection;
    Draw(fast, branch);
    Check(fast.Selection == saved && fast.CommandsVisited == 0);
    tail.Remove();
    var next = root.Add(mesh).Position(-2, 0, 0);
    Draw(fast, next);
    Check(fast.Count == 1026 && !tail.IsAlive && fast.Selection.First != 0);
    Draw(fast, tail);
    Check(fast.Selection.First == 0);
    using (var frame = fast.Begin(240, 128, Matrix4x4.Identity, Vector4.Zero, culling: false))
    {
        var matrix = Matrix4x4.CreateTranslation(2, 0, 0);
        var builder = frame.Mesh(mesh).Transform(matrix);
        matrix.M41 = 7;
        builder.Material(leaf.Material).Draw();
        frame.Draw(scene);
    }
    Check(fast.First.Transform.M41 == 2 && fast.Count == 1027);
    Draw(fast);
    Check(fast.Count == 1026);

    // A retired resource must invalidate a cached hit even if no node was edited.
    mesh.Dispose();
    Reject<ObjectDisposedException>(() => Draw(fast));
    Console.WriteLine("Static scene, incremental replay, mixed draws, group selection and retirement passed.");
}

static void VerifyHierarchy(object owner, Vertex[] vertices, uint[] elements)
{
    using var mesh = new TestMesh(owner);
    mesh.Index(vertices, elements);
    using var panel = new TestTarget(owner);
    var scene = new Scene();
    var root = scene.Group();
    var arm = root.Group().Position(1, 0, 0);
    var node = arm.Add(mesh).Position(-1, 0, 0);
    var far = scene.Add(mesh).Position(0, 0, 1);
    var copy = node;
    Check(copy.IsAlive && node.Parent == arm && node.WorldMatrix == Matrix4x4.Identity);
    Reject<InvalidOperationException>(() => root.Reparent(node));
    Reject<ArgumentException>(() => arm.Reparent(new Scene().Group()));
    root.Transform = Transform.Identity.RotateY(MathF.PI / 2);
    Check(Vector3.Distance(arm.WorldMatrix.Translation, -Vector3.UnitZ) < 1e-5f);
    root.Transform = Transform.Identity;
    node.Transform = node.Transform with { Scale = new(3, 2, 0.5f) };
    var hit = scene.Pick(Vector3.Zero, Vector3.UnitZ * 2);
    Check(hit is { Distance: 0.25f, Triangle: 0 } && hit.Value.Node == node && hit.Value.Normal == Vector3.UnitZ);
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ, 0.2f) is null);
    Check(mesh.PickBytes > 0);
    node.Picking = PickMode.Occlude;
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ) is null);
    node.Picking = PickMode.Ignore;
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == far);
    node.Picking = PickMode.Select;
    node.Mesh = null;
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == far);
    node.Mesh = mesh;
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == node);
    root.Visible = false;
    Check(node.Visible && !node.IsVisible && scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == far);
    root.Visible = true;
    var world = node.WorldMatrix;
    node.Reparent(root, keepWorld: true);
    Check(world == node.WorldMatrix && scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == node);
    arm.Transform = Transform.Identity with { Scale = Vector3.Zero };
    Reject<InvalidOperationException>(() => node.Reparent(arm, keepWorld: true));
    Check(node.Parent == root);
    arm.Transform = Transform.Identity.RotateY(0.7f) with { Scale = new(1, 2, 3) };
    Reject<InvalidOperationException>(() => node.Reparent(arm, keepWorld: true));
    Check(node.Parent == root);
    var pointer = new PanelPointer(new(0.5f), true, 2);
    using (var frame = panel.Begin(240, 120, Matrix4x4.Identity, Vector4.Zero, pointer: pointer))
    {
        Check(frame.Clicked() && frame.Pick(scene)?.Node == node);
        using (frame.Transform(Transform.Identity.Translate(0, 0, 0.25f)))
        {
            Check(frame.Pick(scene) is { Distance: 0.5f });
            frame.Draw(scene);
        }
        frame.Outline(root).Draw();
    }
    Check(panel.Count == 1 && panel.CulledParts == 1 && panel.Selection == (1, 1, 4f));
    using var otherPanel = new TestTarget(owner);
    foreach (bool ortho in new[] { false, true })
    {
        var camera = new OrbitCamera { Orthographic = ortho, Yaw = 0.04f };
        using var frame = otherPanel.Begin(320, 160, camera.Project(2), Vector4.Zero, pointer: pointer);
        Check(frame.Pick(scene)?.Node == far);
        frame.Draw(scene);
    }
    for (var i = -128; i < 1024; ++i)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        root.Position((i & 1) * 0.01f, 0, 0);
        far.Visible = (i & 2) == 0;
        using (var frame = panel.Begin(128, 128, Matrix4x4.Identity, Vector4.Zero, pointer: pointer))
        {
            Check(frame.Pick(scene)?.Node == node);
            frame.Draw(scene);
            frame.Outline(node).Draw();
        }
        if (i >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
    }
    root.Remove();
    var replacement = scene.Add(mesh);
    Check(!copy.IsAlive && !arm.IsAlive && copy != replacement && replacement.IsAlive);
    Reject<InvalidOperationException>(() => copy.Position(0, 0, 0));
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == replacement);
    replacement.Remove();
    far.Remove();
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ) is null && !mesh.IsDisposed);
    var carrier = scene.Group();
    for (int i = 0; i < 128; ++i) carrier.Add(mesh).Position(i + 2, 0, 0);
    var moving = carrier.Add(mesh);
    Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == moving);
    for (int i = -128; i < 1024; i++)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        moving.Position((i & 1) == 0 ? 0 : -2, 0, 0);
        carrier.Visible = (i & 2) == 0;
        var picked = scene.Pick(Vector3.Zero, Vector3.UnitZ);
        Check((picked?.Node == moving) == ((i & 3) == 0));
        if (i >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
    }
    for (int i = -16; i < 1024; ++i)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        moving.Remove();
        moving = carrier.Add(mesh);
        _ = scene.Pick(Vector3.Zero, Vector3.UnitZ);
        if (i >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
    }
    Console.WriteLine("Hierarchy, picking, stale handles and 1024 moving frames passed at 0 B.");
}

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
    internal void Index(Vertex[] vertices, uint[] elements) => EnablePicking(vertices, elements);
    internal int Releases;
    protected override void Release() => Releases++;
}

sealed class TestTarget(object device) : RenderTarget(device)
{
    internal int Resizes, Count;
    internal MeshDraw First;
    internal (int First, int Last, float Width) Selection;
    protected override void Composite(int first, int last, Vector4 color, float width)
        => Selection = (first, last, width);
    protected override void Resize(int width, int height) => Resizes++;
    protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
    {
        Count = draws.Length;
        First = draws.IsEmpty ? default : draws[0];
    }
    protected override void Release() { }
}
