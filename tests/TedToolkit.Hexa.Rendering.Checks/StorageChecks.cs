using System.Numerics;
using System.Runtime.CompilerServices;
using TedToolkit.Hexa.Rendering;

internal static class StorageChecks
{
    internal static void Run(object owner, Vertex[] vertices, uint[] indices)
    {
        using var mesh = new TestMesh(owner);
        mesh.Index(vertices, indices);
        Pages(mesh);
        LinkFlags(mesh);
        CompareCompositions(mesh);
        DensePoses(mesh);
        PromotePages(mesh);
        Refit(owner, mesh);
        PoseBatches(owner, mesh, warmup: true);
        PoseBatches(owner, mesh, warmup: false);
        ChangingVisibility(owner, mesh);
        Console.WriteLine("Pose pages, dense batches, affine composition, shared bounds and in-capacity rebuilding passed.");
    }

    private static void LinkFlags(Mesh mesh)
    {
        var scene = new Scene(1);
        var parent = scene.Group().Scale(2);
        var child = parent.Add(mesh).Scale(3);
        Check(child.WorldMatrix == Matrix4x4.CreateScale(6));
        // Changing the first child must preserve the parent's local basis.
        // Changing the local basis must preserve the link to that child.
        var sibling = parent.Add(mesh).Position(1, 0, 0);
        child.Reparent(null);
        Check(child.Parent is null && child.WorldMatrix == Matrix4x4.CreateScale(3));
        Check(parent.Scale == new Vector3(2) && sibling.WorldMatrix.Translation.X == 2);
        parent.Scale = Vector3.One;
        Check(sibling.Parent == parent && sibling.WorldMatrix.Translation.X == 1);
        parent.Scale = new Vector3(-2);
        Check(sibling.WorldMatrix.Translation.X == -2);
        child.Reparent(parent);
        Check(child.WorldMatrix == Matrix4x4.CreateScale(-6));
        sibling.Remove();
        Check(parent.Scale == new Vector3(-2));
        parent.Remove();
        Check(!child.IsAlive);
        var replacement = scene.Add(mesh);
        Check(replacement.Parent is null && replacement.WorldMatrix == Matrix4x4.Identity);
        RejectWrite(parent);
        RejectWrite(default);
        Check(replacement.Position == Vector3.Zero);

        static void RejectWrite(SceneNode stale)
        {
            // A recycled slot may already contain the requested position.
            try { stale.Position = Vector3.Zero; }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("A stale position write succeeded.");
        }
    }

    private static void Pages(Mesh mesh)
    {
        var small = new Scene(1);
        long initial = small.StorageBytes;
        var only = small.Add(mesh).Scale(2);
        Check(small.StorageBytes - initial <= 128);
        var sibling = small.Add(mesh).Scale(3);
        Check(only.WorldMatrix == Matrix4x4.CreateScale(2) && sibling.WorldMatrix == Matrix4x4.CreateScale(3));

        var scene = new Scene(1024);
        var root = scene.Group();
        var leaves = new SceneNode[1023];
        for (int i = 0; i < leaves.Length; i++) leaves[i] = root.Add(mesh).Position(i, 0, 0);
        var leaf = leaves[^1];
        long compact = scene.StorageBytes;
        Check(compact <= 85L * 1024 && leaf.WorldMatrix.Translation.X == 1022);
        Check(scene.StorageBytes == compact);
        var copy = leaf;
        copy.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f);
        long sparse = scene.StorageBytes;
        Check(sparse > compact && sparse - compact <= 8192 && leaf.Rotation == copy.Rotation);
        var metal = Material.Metal(Vector3.One);
        copy.Material = metal;
        Check(leaf.Material == metal && leaves[0].Material != metal);
        copy.Remove();
        var replacement = root.Add(mesh);
        Check(!leaf.IsAlive && replacement.Transform == Transform.Identity);
        Check(replacement.WorldMatrix == Matrix4x4.Identity && replacement.Material != metal);

        // An inherited basis can occupy pages whose locals are all translations.
        var turn = Transform.Identity.RotateZ(0.4f);
        root.Transform = turn;
        Check(replacement.WorldMatrix == turn.Matrix);
        long dense = scene.StorageBytes;
        Check(dense > sparse && dense <= 154L * 1024);
        for (int i = -16; i < 1024; ++i)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            root.Transform = (i & 1) == 0 ? Transform.Identity : turn;
            var world = leaves[127].WorldMatrix;
            Check(leaves[127].Rotation == Quaternion.Identity);
            Check(world == leaves[127].Transform.Matrix * root.Transform.Matrix);
            Check(scene.StorageBytes == dense);
            if (i >= 0) Check(before == GC.GetAllocatedBytesForCurrentThread());
        }

        // Growing the slot array must preserve both the old and new pose pages.
        var extra = root.Add(mesh).Scale(-2);
        Check(extra.WorldMatrix == extra.Transform.Matrix * root.WorldMatrix);
        Check(replacement.WorldMatrix == root.WorldMatrix);
    }

    private static void PromotePages(Mesh mesh)
    {
        // Seven of eight reserved pages have a basis. Even the untouched page
        // must accept its first rotation without another allocation after promotion.
        const int count = 1023;
        var scene = new Scene(count);
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i) nodes[i] = scene.Add(mesh);
        for (int page = 0; page < 7; ++page) nodes[page * 128].Scale = new Vector3(2);
        var saved = nodes[0].WorldMatrix;
        for (int i = 1; i <= 64; ++i) nodes[i].Scale = new Vector3(-3);
        Check(nodes[0].WorldMatrix == saved && nodes[64].WorldMatrix == Matrix4x4.CreateScale(-3));

        long bytes = scene.StorageBytes;
        long allocations = GC.GetAllocatedBytesForCurrentThread();
        nodes[^1].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f);
        Check(nodes[^1].WorldMatrix == nodes[^1].Transform.Matrix);
        Check(scene.StorageBytes == bytes && GC.GetAllocatedBytesForCurrentThread() == allocations);
        long updates = scene.WorldUpdates;
        nodes[^1].Transform = nodes[^1].Transform;
        var value = nodes[0].Transform;
        nodes[0].Transform = value with { Rotation = new Quaternion(0, 0, 0, 2) };
        Check(nodes[0].WorldMatrix == saved && scene.WorldUpdates == updates);

        foreach (var invalid in new[] { value with { Rotation = default }, value with { Position = new Vector3(float.NaN) } })
        {
            try
            {
                nodes[0].Transform = invalid;
                throw new InvalidOperationException("Invalid transform accepted.");
            }
            catch (ArgumentException)
            {
                Check(nodes[0].Transform == value && nodes[0].WorldMatrix == saved && scene.WorldUpdates == updates);
            }
        }
    }

    private static void DensePoses(Mesh mesh)
    {
        // Leave a partial last page and a tail of one to three SIMD lanes.
        const int count = 513;
        var scene = new Scene(count + 2);
        var parent = scene.Group().Position(1, -2, 3);
        var other = scene.Group().Scale(new Vector3(-1, 2, 3)).Rotation(Quaternion.CreateFromYawPitchRoll(0.3f, 0.1f, -0.4f));
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i)
            nodes[i] = (i % 37 == 0 ? other : parent).Add(mesh);
        _ = parent.WorldMatrix;
        var order = Enumerable.Range(0, count).ToArray();
        var random = new Random(9876);
        long storage = 0;
        for (int frame = 0; frame < 33; ++frame)
        {
            random.Shuffle(order);
            int edits = count - frame % 4;
            long world = scene.WorldUpdates;
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (int i in order.AsSpan(0, edits))
            {
                float t = (i + frame) * 0.031f;
                var rotation = Quaternion.CreateFromYawPitchRoll(t, 2 * t, -t);
                var scale = new Vector3(i % 3 - 1, -0.25f, 1.5f);
                var value = new Transform(new(i, frame + 1, -i), rotation, scale);
                if ((i + frame) % 29 == 0) value = Transform.Identity with { Position = value.Position };
                nodes[i].Transform = value;
                Check(nodes[i].Position == value.Position && nodes[i].Scale == value.Scale);
            }
            foreach (var node in nodes)
            {
                var expected = node.Transform.Matrix * node.Parent!.Value.WorldMatrix;
                var actual = node.WorldMatrix;
                for (int r = 0; r < 4; ++r)
                for (int c = 0; c < 4; ++c)
                    Check(MathF.Abs(actual[r, c] - expected[r, c]) < 0.0005f);
            }
            Check(scene.WorldUpdates == world + edits);
            if (frame == 0) storage = scene.StorageBytes;
            else Check(scene.StorageBytes == storage && GC.GetAllocatedBytesForCurrentThread() == before);
        }

        var saved = nodes[^1].WorldMatrix;
        var extra = scene.Add(mesh).Scale(3);
        Check(extra.WorldMatrix == Matrix4x4.CreateScale(3) && nodes[^1].WorldMatrix == saved);
        var retired = nodes[7];
        retired.Remove();
        var fresh = scene.Add(mesh);
        Check(!retired.IsAlive && fresh.Transform == Transform.Identity && fresh.WorldMatrix == Matrix4x4.Identity);
    }

    private static void CompareCompositions(Mesh mesh)
    {
        var scene = new Scene();
        var parent = scene.Group();
        var group = parent.Group();
        var node = group.Add(mesh);
        for (int i = 0; i < 256; ++i)
        {
            // Child-first edits, mirrored scales, a sheared world basis and identity transitions.
            var angle = i * 0.03f;
            node.Transform = i % 3 == 0 ? Transform.Identity : Transform.Identity.RotateX(angle).Translate(1, 2, 3);
            group.Transform = Transform.Identity.RotateY(-angle) with { Scale = new(2, -1, 0.75f) };
            parent.Transform = i % 5 == 0 ? Transform.Identity : Transform.Identity.RotateZ(angle).Translate(-4, 1, 0);
            Verify();
            node.Position += Vector3.One;
            parent.Position -= Vector3.UnitZ;
            Verify();
        }
        node.Reparent(null);
        Check(node.WorldMatrix == node.Transform.Matrix);
        node.Reparent(group);
        Verify();

        void Verify()
        {
            var expected = node.Transform.Matrix * (group.Transform.Matrix * parent.Transform.Matrix);
            var actual = node.WorldMatrix;
            for (int r = 0; r < 4; ++r)
            for (int c = 0; c < 4; ++c)
                Check(MathF.Abs(actual[r, c] - expected[r, c]) < 0.00001f);
        }
    }

    private sealed class PoseTarget(object owner) : RenderTarget(owner)
    {
        internal bool Compact, Translation;
        internal int Changes;
        protected override void Resize(int width, int height) { }
        protected override void Release() { }
        protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
        {
            Compact = BatchUpdate is UpdateKind.Transform or UpdateKind.Translation;
            Translation = BatchUpdate == UpdateKind.Translation;
            Changes = ChangedCommands.Length;
            foreach (ref readonly var draw in draws)
            {
                Check(draw.Node.IsAlive && draw.Node.Material == draw.Material);
                Check(draw.Node.WorldMatrix == draw.Transform);
            }
        }
    }

    private static void PoseBatches(object owner, Mesh mesh, bool warmup)
    {
        const int count = 769, edits = 257;
        var scene = new Scene(count + 1);
        var group = scene.Group();
        group.Transform = Transform.Identity.RotateY(0.2f) with { Scale = new(2, -1, 0.75f) };
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i) nodes[i] = group.Add(mesh).Position(i, 0, 0);
        using var fast = new PoseTarget(owner);
        using var slow = new PoseTarget(owner);
        Draw(fast);
        Draw(slow);
        var order = Enumerable.Range(0, count).ToArray();
        var random = new Random(42);
        var budget = new PoseAllocationCheck(nameof(PoseBatches), warmup);
        for (int frame = -PoseAllocationCheck.SetupFrames; frame < budget.Frames; ++frame)
        {
            random.Shuffle(order);
            long world = scene.WorldUpdates;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool translation = (frame & 1) != 0;
            foreach (int i in order.AsSpan(0, edits))
            {
                // Repeated writes must leave one final pose per node.
                nodes[i].Position = Vector3.Zero;
                var p = new Vector3(i, frame + PoseAllocationCheck.SetupFrames + 2, 0);
                if (translation) nodes[i].Position = p;
                else nodes[i].Transform = new Transform(p, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * 0.01f), new(1, 2, 1));
            }
            long updated = GC.GetAllocatedBytesForCurrentThread();
            Draw(fast);
            budget.Verify(frame, updated - before, GC.GetAllocatedBytesForCurrentThread() - updated);
            Check(fast.Compact && fast.Translation == translation && fast.Changes == edits);
            Check(scene.WorldUpdates == world + edits && fast.CommandsVisited == edits && fast.Snapshots == 1);
            var leaf = nodes[order[0]];
            var expected = leaf.Transform.Matrix * group.Transform.Matrix;
            var actual = leaf.WorldMatrix;
            for (int r = 0; r < 4; ++r)
            for (int c = 0; c < 4; ++c)
                Check(MathF.Abs(actual[r, c] - expected[r, c]) < 0.0002f);
            if (translation)
            {
                Draw(slow);
                Check(!slow.Compact && slow.Snapshots == 1);
            }
        }

        budget.Report();

        // A lower-priority material write can share a pending pose slot.
        for (int i = 0; i < edits; ++i) nodes[i].Position += Vector3.One;
        nodes[0].Material = Material.Metal(Vector3.One);
        Draw(fast);
        Check(!fast.Compact);
        for (int i = 0; i < edits; ++i) nodes[i].Position += Vector3.One;
        group.Position += Vector3.UnitX;
        Draw(fast);
        Check(!fast.Compact && fast.Changes == count);

        void Draw(PoseTarget panel)
        {
            using var frame = panel.Begin(32, 32, Matrix4x4.Identity, Vector4.Zero, culling: false);
            frame.Draw(scene);
        }
    }

    private static void ChangingVisibility(object owner, Mesh mesh)
    {
        const int count = 513;
        using var panel = new PoseTarget(owner);
        var scene = new Scene(count);
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i) nodes[i] = scene.Add(mesh).Position(i * 4, 0, 0);
        Draw();
        for (int frame = 1; frame < 16; ++frame)
        {
            for (int i = count - 1; i >= 0; --i)
            {
                var position = new Vector3((i - frame) * 4, 0, 0);
                if ((frame & 1) != 0) nodes[i].Position = position;
                else nodes[i].Transform = new(position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * 0.1f),
                    new(1.1f, 0.8f, 1));
            }
            Draw();
            Check(!panel.Compact && panel.VisibleParts == 1 && panel.Snapshots == 1);
            Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == nodes[frame]);
        }

        void Draw()
        {
            using var view = panel.Begin(32, 32, Matrix4x4.Identity, Vector4.Zero);
            view.Draw(scene);
        }
    }

    private static void Refit(object owner, Mesh mesh)
    {
        using var panel = new TestTarget(owner);
        foreach (int count in new[] { 1, 2, 3, 7, 16, 63, 129, 513 })
        {
            var scene = new Scene(count);
            var nodes = new SceneNode[count];
            for (int i = 0; i < count; ++i)
                nodes[i] = scene.Add(mesh).Position((count - i) * 4, 0, 0);
            Check(scene.Pick(Vector3.Zero, Vector3.UnitZ) is null);
            Check(scene.SpatialIndexBytes <= (count + 1) * 68L);
            for (int i = 0; i < count; ++i)
            {
                var node = nodes[i];
                node.Position = Vector3.Zero;
                if ((i & 1) == 0) Draw();
                Check(scene.Pick(Vector3.Zero, Vector3.UnitZ)?.Node == node);
                if ((i & 1) != 0) Draw();
                Check(panel.VisibleParts == 1 && panel.First.Node == node);
                node.Position = new((count - i) * 4, 0, 0);
                Check(scene.Pick(Vector3.Zero, Vector3.UnitZ) is null);
            }

            void Draw()
            {
                using var view = panel.Begin(32, 32, Matrix4x4.Identity, Vector4.Zero);
                view.Draw(scene);
            }
        }
    }

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
    {
        if (!ok) throw new InvalidOperationException(expression);
    }
}
