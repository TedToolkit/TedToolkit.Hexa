using System.Numerics;
using System.Runtime.CompilerServices;
using TedToolkit.Hexa.Rendering;

internal static class MaterialChecks
{
    private static readonly Material White = Material.Simple(Vector4.One);
    private static readonly Material Steel = Material.Metal(new Vector3(0.7f, 0.75f, 0.8f));
    private static readonly Material Red = Material.Paint(Vector3.UnitX);

    internal static void Run(object owner, Vertex[] vertices, uint[] indices)
    {
        using var mesh = new TestMesh(owner);
        mesh.Index(vertices, indices);
        EditAndReplay(owner, mesh);
        Storage(mesh);
        GrowAndReuse(mesh);
        MapLifetime(owner, mesh);
        Console.WriteLine("Material sharing, independent edits, map identity, retirement and dense fallback passed.");
    }

    private static void EditAndReplay(object owner, Mesh mesh)
    {
        using var fast = new TestTarget(owner);
        using var slow = new TestTarget(owner);
        var scene = new Scene(32);
        var left = scene.Add(mesh).Material(Steel);
        var right = scene.Add(mesh).Position(4, 0, 0).Material(Steel);
        var copy = left;
        var snapshot = left.Material;
        Draw(fast);
        Draw(slow);
        long updates = scene.WorldUpdates;
        copy.Material = Red;
        Draw(fast);
        Check(fast.CommandsVisited == 1 && fast.First.Material == Red);
        Check(left.Material == Red && snapshot == Steel && right.Material == Steel);
        Check(scene.WorldUpdates == updates && slow.First.Material == Steel);
        left.Material = Red;
        Draw(fast);
        Check(fast.CommandsVisited == 0);
        right.Material = default;
        Draw(fast);
        Check(fast.CommandsVisited == 0 && right.Material == default && left.Material == Red);
        Draw(fast, 4);
        Check(fast.First.Node == right && fast.First.Material == default);
        Draw(slow);
        Check(slow.First.Material == Red && slow.Snapshots == 1);
        for (int i = 0; i < 128; i++)
        {
            left.Material = Material.Paint(Vector3.One, i / 128f);
            Draw(fast);
        }
        Draw(slow);
        Check(slow.Snapshots == 2 && slow.First.Material == left.Material);
        left.Material = right.Material = Steel;
        left.Remove();
        var next = scene.Add(mesh);
        Check(next.Material == White && !copy.IsAlive && right.Material == Steel);

        void Draw(TestTarget target, int x = 0)
        {
            using var view = target.Begin(64, 64, Matrix4x4.CreateTranslation(-x, 0, 0), Vector4.Zero);
            view.Draw(scene);
        }
    }

    private static void Storage(Mesh mesh)
    {
        const int count = 4096;
        var scene = new Scene(count);
        var nodes = new SceneNode[count];
        long empty = scene.StorageBytes;
        for (int i = 0; i < count; i++) nodes[i] = scene.Add(mesh);
        Check(scene.StorageBytes == empty);
        nodes[0].Material = Steel;
        long shared = scene.StorageBytes;
        for (int i = 1; i < count; i++) nodes[i].Material = Material.Metal(Steel.BaseColor);
        Check(shared == scene.StorageBytes && shared - empty <= (count + 1) * sizeof(int) + 64);
        for (int i = 0; i < count; ++i) nodes[i].Material = Color(i % 256);
        Check(scene.StorageBytes - empty < count * 8L);
        for (int i = 0; i < count; ++i) Check(nodes[i].Material == Color(i % 256));

        // Exhaust the palette, including the transition to direct values.
        for (int i = 0; i < count; ++i) nodes[i].Material = Color(i);
        Check(scene.StorageBytes - empty == (count + 1) * Unsafe.SizeOf<Material>());
        for (int i = 0; i < count; ++i) Check(nodes[i].Material == Color(i));
        nodes[0].Remove();
        Check(scene.Add(mesh).Material == White);

        static Material Color(int i) => i == 0 ? Steel : Material.Paint(new Vector3(i / (float)count, 1, 0));
    }

    private static void GrowAndReuse(Mesh mesh)
    {
        var scene = new Scene(15);
        var group = scene.Group();
        var nodes = new SceneNode[14];
        for (int i = 0; i < nodes.Length; i++)
            nodes[i] = group.Add(mesh).Material(Material.Metal(Vector3.One, i / 16f));
        // Grow after a diverse start, then share across the new capacity.
        for (int i = 0; i < 512; ++i) scene.Add(mesh).Material(Steel);
        for (int i = 0; i < nodes.Length; i++)
            Check(nodes[i].Material == Material.Metal(Vector3.One, i / 16f));

        long before = scene.StorageBytes;
        for (int i = -8; i < 1024; ++i)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            group.Remove();
            group = scene.Group();
            for (int j = 0; j < nodes.Length; ++j)
            {
                var node = group.Add(mesh);
                Check(node.Material == White && !nodes[j].IsAlive);
                nodes[j] = node.Material(Material.Paint(new Vector3(j / 16f, (i + 8) / 2048f, 1)));
            }
            _ = group.IsVisible;
            if (i >= 0) Check(allocated == GC.GetAllocatedBytesForCurrentThread());
        }
        Check(scene.StorageBytes == before);
    }

    // Equal-looking wrappers can represent different native textures or devices.
    private sealed class Maps(object owner) : MaterialMaps(owner)
    {
        public override bool Equals(object? obj) => obj is Maps;
        public override int GetHashCode() => 0;
        protected override void Release() { }
    }

    private static void MapLifetime(object owner, Mesh mesh)
    {
        var scene = new Scene(128);
        var first = scene.Add(mesh);
        var second = scene.Add(mesh);
        for (int i = 0; i < 16; ++i) scene.Add(mesh).Material(Material.Paint(Vector3.One, i / 16f));
        using var a = new Maps(owner);
        using var b = new Maps(owner);
        first.Material = Steel.WithMaps(a);
        second.Material = Steel.WithMaps(b);
        Check(first.Material != second.Material && ReferenceEquals(second.Material.Maps, b));
        first.Material = second.Material;
        second.Remove();
        Check(!b.IsDisposed && ReferenceEquals(first.Material.Maps, b));

        var released = AssignAndClear(owner, first);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Check(!released.IsAlive);
        GC.KeepAlive(scene);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AssignAndClear(object owner, SceneNode node)
    {
        using var maps = new Maps(owner);
        node.Material = Steel.WithMaps(maps);
        var reference = new WeakReference(maps);
        node.Material = White;
        return reference;
    }

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
    {
        if (!ok) throw new InvalidOperationException(expression);
    }
}
