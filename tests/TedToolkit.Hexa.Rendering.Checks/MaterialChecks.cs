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
        CollidingFinishes(mesh);
        ShuffledReplay(owner, mesh, spread: false);
        ShuffledReplay(owner, mesh, spread: true);
        ChangingSelection(owner, mesh);
        DenseAndSparseReplay(owner, mesh);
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

    private static void CollidingFinishes(Mesh mesh)
    {
        // Cancel the green-channel polynomial term with blue. All 32
        // different tints have the same full hash, even after table growth.
        const int count = 32;
        var scene = new Scene(256);
        var parts = new SceneNode[count];
        for (int i = 0; i < count; i++) parts[i] = scene.Add(mesh).Material(Tint(i));
        long storage = scene.StorageBytes;
        var copy = scene.Add(mesh);
        for (int pass = 0; pass < count; ++pass)
        {
            int hole = pass * 7 % count;
            parts[hole].Material = White;
            for (int i = count - 1; i >= 0; i--)
            {
                if (i == hole) continue;
                copy.Material = Tint(i);
                Check(copy.Material == parts[i].Material);
                // Rejoin through a hole. An early stop or a false match
                // would duplicate a finish or modify one of its other owners.
                parts[hole].Material = Tint(hole);
                Check(scene.StorageBytes == storage && copy.Material == Tint(i));
                parts[hole].Material = White;
            }
            copy.Material = White;
            parts[hole].Material = Tint(hole);
        }
        for (int i = 0; i < count; i++) Check(parts[i].Material == Tint(i));

        static Material Tint(int i)
        {
            const uint half = 0x3F000000, prime = 16777619;
            float green = BitConverter.UInt32BitsToSingle(half + (uint)i);
            float blue = BitConverter.UInt32BitsToSingle(half - (uint)i * prime);
            return Material.Simple(new Vector4(0, green, blue, 1));
        }
    }

    private static void ShuffledReplay(object owner, Mesh mesh, bool spread)
    {
        const int count = 4096;
        int total = spread ? 100_000 : count;
        var scene = new Scene(Math.Max(total, count * 4));
        var parts = new SceneNode[count];
        var expected = new Material[count];
        var order = Enumerable.Range(0, count).ToArray();
        var random = new Random(42);
        var selected = new bool[total];
        selected.AsSpan(0, count).Fill(true);
        if (spread) random.Shuffle(selected);
        int next = 0;
        SceneNode outside = default;
        foreach (bool visible in selected)
        {
            var part = scene.Add(mesh).Material(Steel);
            if (visible) parts[next++] = part;
            else outside = part.Position(4, 0, 0);
        }
        using var panel = new BatchTarget(owner, expected);
        for (int frame = -8; frame < 128; ++frame)
        {
            random.Shuffle(order);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long storage = scene.StorageBytes;
            for (int i = 0; i < count; ++i)
            {
                int slot = order[i];
                // Alternate a full palette with shared runs. Hold copies of
                // the expected values independently of the renderer.
                var value = (frame & 1) == 0 ? Material.Metal(Vector3.One, i / (float)count) : Steel;
                expected[slot] = value;
                parts[slot].Material = value;
            }
            using (var view = panel.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero))
                view.Draw(scene);
            if (frame < 0) continue;
            Check(before == GC.GetAllocatedBytesForCurrentThread() && storage == scene.StorageBytes);
            Check(panel.CommandsVisited == count && panel.BoundsVisited == 0 && panel.Snapshots == 1);
        }

        if (!spread) return;
        // The batch size equals the visible count, but one edit is culled
        // and one visible node is untouched. A delayed panel spans two batches.
        using var slow = new BatchTarget(owner, expected);
        Draw(slow);
        for (int i = 1; i < count; ++i) parts[i].Material = expected[i] = Red;
        outside.Material = Red;
        Draw(panel);
        Check(panel.LastChanges == count - 1 && parts[0].Material == Steel);
        for (int i = 0; i < count; ++i) parts[i].Material = expected[i] = White;
        Draw(panel);
        Draw(slow);
        Check(!slow.LastBatchOnly && slow.Snapshots == 1 && slow.CommandsVisited == 2 * count - 1);
        Check(outside.Material == Red && panel.LastChanges == count);

        void Draw(BatchTarget target)
        {
            using var view = target.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero);
            view.Draw(scene);
        }
    }

    private static void ChangingSelection(object owner, Mesh mesh)
    {
        const int total = 100_000, count = 4096;
        var scene = new Scene(total);
        var parts = new SceneNode[total];
        var expected = new Material[total];
        for (int i = 0; i < total; ++i)
        {
            parts[i] = scene.Add(mesh).Material(Steel);
            expected[i] = Steel;
        }
        using var panel = new BatchTarget(owner, expected);
        var random = new Random(1234);
        var order = Enumerable.Range(0, total).ToArray();
        // Change the subset as well as its order. Cross a journal wrap
        // with every command retained, checking unedited slots as well.
        for (int frame = -2; frame < 52; ++frame)
        {
            random.Shuffle(order);
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (int index in order.AsSpan(0, count))
            {
                var next = expected[index] == Steel ? Red : Steel;
                parts[index].Material = expected[index] = next;
            }
            using (var view = panel.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero, culling: false))
                view.Draw(scene);
            if (frame < 0) continue;
            Check(before == GC.GetAllocatedBytesForCurrentThread());
            Check(panel.LastBatchOnly && panel.LastChanges == count && panel.CommandsVisited == count && panel.Snapshots == 1);
        }
    }

    private static void DenseAndSparseReplay(object owner, Mesh mesh)
    {
        const int count = 137;
        var scene = new Scene(count);
        var parts = new SceneNode[count];
        var expected = new Material[count];
        for (int i = 0; i < count; ++i)
        {
            parts[i] = scene.Add(mesh).Material(Steel);
            expected[i] = Steel;
        }
        using var fast = new BatchTarget(owner, expected);
        using var slow = new BatchTarget(owner, expected);
        Draw(fast);
        Draw(slow);
        // A nonzero origin, a hole and a panel one batch behind.
        for (int i = count - 3; i >= 2; --i) parts[i].Material = expected[i] = Red;
        Draw(fast);
        Check(fast.CommandsVisited == count - 4);
        for (int i = count - 2; i >= 1; --i)
            if (i != count / 2) parts[i].Material = expected[i] = White;
        Draw(fast);
        Check(fast.CommandsVisited == count - 3);
        Draw(slow);
        Check(slow.Snapshots == 1 && slow.CommandsVisited == count * 2 - 7);

        // A retired slot and its replacement may both appear in the pending list.
        // Reusing the index must never replay a material onto a stale handle.
        for (int i = 0; i < count; ++i) parts[i].Material = Steel;
        var stale = parts[^1];
        stale.Remove();
        parts[^1] = scene.Add(mesh).Material(Red);
        Array.Fill(expected, Steel);
        expected[^1] = Red;
        Draw(fast);
        Check(!fast.LastBatchOnly && !stale.IsAlive && parts[^1].IsAlive && fast.VisibleParts == count);

        void Draw(BatchTarget target)
        {
            using var view = target.Begin(64, 64, Matrix4x4.Identity, Vector4.Zero);
            view.Draw(scene);
        }
    }

    private sealed class BatchTarget(object owner, Material[] expected) : RenderTarget(owner)
    {
        internal bool LastBatchOnly { get; private set; }
        internal int LastChanges { get; private set; }
        protected override void Resize(int width, int height) { }
        protected override void Release() { }
        protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
        {
            LastBatchOnly = MaterialBatchOnly;
            LastChanges = ChangedCommands.Length;
            Check(draws.Length == expected.Length);
            for (int i = 0; i < draws.Length; i++)
                Check(draws[i].Material == expected[i] && draws[i].Node.Material == expected[i]);
        }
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
        int entryBytes = Unsafe.SizeOf<Material>() + 2 * sizeof(int); // Count and cell.
        Check(shared == scene.StorageBytes && shared - empty <= entryBytes);
        for (int i = 0; i < count; ++i) nodes[i].Material = Color(i % 256);
        Check(scene.StorageBytes - empty <= 256L * (entryBytes + 2 * sizeof(int)));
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
