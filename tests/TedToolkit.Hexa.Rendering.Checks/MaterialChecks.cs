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
        ExclusiveEdits(mesh);
        PaletteReuse(mesh);
        JournalWrap(owner, mesh);
        BatchEdits(owner, mesh);
        MixedReplay(owner, mesh, vertices, indices);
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
        Check(fast.CommandsVisited == 1 && fast.First.Material == Red && fast.BoundsVisited == 0);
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

    private static void ExclusiveEdits(Mesh mesh)
    {
        // Fill a hashed palette exactly. A missed merge or leaked key forces growth.
        const int colors = 256;
        var scene = new Scene(colors * 4);
        var nodes = new SceneNode[colors];
        for (int i = 0; i < colors; i++) nodes[i] = scene.Add(mesh).Material(Finish(i));
        var spare = scene.Add(mesh);
        long bytes = scene.StorageBytes;
        for (int i = -64; i < 4096; ++i)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            int index = i & (colors - 1);
            var part = nodes[index];
            var neighbor = nodes[(index + 1) % colors];
            var original = part.Material;
            var other = neighbor.Material;
            part.Material = Material.Metal(Vector3.One, (i + 64) / 8192f);
            Check(neighbor.Material == other);
            part.Material = other;
            // Only a real merge frees space for the spare without growing.
            spare.Material = original;
            part.Material = original;
            spare.Material = White;
            Check(part.Material == Finish(index) && neighbor.Material == other);
            if (i >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
        }
        Check(scene.StorageBytes == bytes);
        for (int i = 0; i < colors; i++) Check(nodes[i].Material == Finish(i));

        static Material Finish(int i) => Material.Paint(new Vector3(i / (float)colors));
    }

    private static void PaletteReuse(Mesh mesh)
    {
        var scene = new Scene(128);
        var zero = scene.Add(mesh).Material(new Material(Vector3.Zero, 0, 0));
        var tint = scene.Add(mesh).Material(Material.Simple(new Vector4(float.NaN, 0, 0, 1)));
        // Fill a hashed table. Look up equal encodings after unrelated writes,
        // so the previous-entry shortcut cannot hide inconsistent bucket indices.
        for (int i = 0; i < 14; ++i)
            scene.Add(mesh).Material(Material.Metal(Vector3.One, i / 16f));
        long storage = scene.StorageBytes;
        var a = scene.Add(mesh).Material(new Material(new Vector3(-0f), -0f, -0f));
        var b = scene.Add(mesh).Material(Material.Simple(new Vector4(-float.NaN, -0f, 0, 1)));
        Check(a.Material == zero.Material && b.Material == tint.Material && scene.StorageBytes == storage);

        // Retiring the most recent entry must invalidate the hint. A free
        // entry contains default(Material), which is itself a valid surface.
        a.Material = Red;
        a.Remove();
        var c = scene.Add(mesh);
        c.Material = default;
        b.Material = Steel;
        Check(c.Material == default && tint.Material != b.Material);
        b.Material = White;
        a = scene.Add(mesh);
        a.Material = default;
        b.Material = Red;
        Check(a.Material == default && c.Material == default && b.Material == Red);
    }

    private static void JournalWrap(object owner, Mesh mesh)
    {
        // The journal is twice the reserved slot count, including the root.
        const int reserved = 10, capacity = (reserved + 1) * 2;
        var scene = new Scene(reserved);
        using var fast = new TestTarget(owner);
        using var slow = new TestTarget(owner);
        var first = scene.Add(mesh).Material(Steel);
        var second = scene.Add(mesh).Material(Red);
        Draw(fast);
        Draw(slow);
        for (int i = 0; i < capacity; ++i)
        {
            var part = (i & 1) == 0 ? first : second;
            part.Material = Material.Metal(Vector3.One, i / (float)capacity);
            Draw(fast);
        }
        Draw(slow);
        Check(slow.Snapshots == 1 && slow.CommandsVisited == capacity);
        Check(slow.First.Material == first.Material);
        for (int i = 0; i <= capacity; ++i)
        {
            first.Material = (i & 1) == 0 ? Red : Steel;
            Draw(fast);
        }
        Draw(slow);
        Check(slow.Snapshots == 2 && slow.First.Material == Red);
        for (int i = 0; i < reserved; ++i) scene.Add(mesh);
        Draw(fast);
        first.Material = White;
        Draw(fast);
        Check(fast.CommandsVisited == 1 && fast.First.Material == White && fast.BoundsVisited == 0);

        void Draw(TestTarget panel)
        {
            using var view = panel.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero);
            view.Draw(scene);
        }
    }

    private static void BatchEdits(object owner, Mesh mesh)
    {
        const int count = 128;
        using var panel = new TestTarget(owner);
        var scene = new Scene(count * 4);
        var parts = new SceneNode[count];
        for (int i = 0; i < count; ++i) parts[i] = scene.Add(mesh).Material(Steel);
        Draw();
        long world = scene.WorldUpdates;
        for (int frame = -31; frame < 1024; ++frame)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            // Split one shared finish into unique values, animate, then merge again.
            for (int i = 0; i < count; ++i)
                parts[i].Material = (frame & 3) == 0 ? Steel
                    : Material.Metal(new Vector3(i / (float)count), (frame + 32) / 2048f);
            Draw();
            Check(panel.Count == count && panel.CommandsVisited == count && panel.BoundsVisited == 0);
            Check(panel.First.Material == panel.First.Node.Material && scene.WorldUpdates == world);
            if (frame >= 0) Check(GC.GetAllocatedBytesForCurrentThread() == before);
        }
        Check(panel.Snapshots == 1);

        void Draw()
        {
            using var view = panel.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero);
            view.Draw(scene);
        }
    }

    private static void MixedReplay(object owner, Mesh mesh, Vertex[] vertices, uint[] indices)
    {
        using var fast = new TestTarget(owner);
        using var slow = new TestTarget(owner);
        using var replacement = new TestMesh(owner);
        replacement.Index(vertices, indices);
        var scene = new Scene(32);
        var root = scene.Group();
        var node = root.Add(mesh).Material(Steel);
        Draw(fast);
        Draw(slow);
        var snapshot = fast.First;
        node.Material = Red;
        node.Material = White;
        Draw(fast);
        Check(fast.BoundsVisited == 0 && fast.CommandsVisited == 1);
        Check(snapshot.Material == Steel && fast.First.Material == White);
        Check(snapshot.Transform == fast.First.Transform && snapshot.Node == fast.First.Node);
        node.Material = Red;
        node.Mesh = replacement;
        node.Material = Steel;
        Draw(fast);
        Check(fast.BoundsVisited == 1 && fast.First.Mesh == replacement && fast.First.Material == Steel);
        root.Position = new(4, 0, 0);
        node.Material = Red;
        Draw(fast);
        Check(fast.VisibleParts == 0);
        node.Material = White;
        Draw(fast);
        Check(fast.CommandsVisited == 0 && fast.BoundsVisited == 0);
        Draw(slow);
        Check(slow.VisibleParts == 0 && slow.Snapshots == 1);
        node.Material = Red;
        Draw(fast, 4);
        Check(fast.First.Material == Red && fast.First.Transform.Translation.X == 4);
        node.Material = Steel;
        node.Position = new(0.1f, 0, 0);
        Draw(fast, 4);
        Check(fast.First.Material == Steel && fast.First.Transform.Translation.X == 4.1f);

        // A material-only replay must still validate changed maps. A rejected
        // edit invalidates the panel cursor so a valid retry gets a fresh snapshot.
        using var maps = new Maps(owner);
        node.Material = Red.WithMaps(maps);
        bool rejected = false;
        try { Draw(fast, 4); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected);
        node.Material = Red;
        Draw(fast, 4);
        Check(fast.First.Material == Red && fast.Snapshots == 2);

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
