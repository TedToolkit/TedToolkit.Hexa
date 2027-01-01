using System.Numerics;
using System.Runtime.CompilerServices;
using TedToolkit.Hexa.Rendering;

internal static class FrustumChecks
{
    private const float Half = 0.25f;

    private sealed class Probe(object device) : RenderTarget(device)
    {
        internal readonly List<SceneNode> Nodes = [];
        internal int First, Last, Changes;
        protected override void Resize(int width, int height) { }
        protected override void Release() { }
        protected override void Render(in Matrix4x4 camera, Vector4 background, ReadOnlySpan<MeshDraw> draws)
        {
            Changes = ChangedCommands.Length;
            Nodes.Clear();
            foreach (ref readonly var draw in draws) Nodes.Add(draw.Node);
        }
        protected override void Composite(int first, int last, Vector4 color, float width)
            => (First, Last) = (first, last);

        internal void Draw(Scene scene, in Matrix4x4 camera, SceneNode selection = default,
            bool cull = true, Matrix4x4? pose = null)
        {
            using var view = Begin(640, 480, camera, Vector4.Zero, culling: cull);
            using (view.Transform(pose ?? Matrix4x4.Identity)) view.Draw(scene);
            if (selection.IsAlive) view.Outline(selection).Draw();
        }
    }

    internal static void Run(object owner)
    {
        using var box = new TestMesh(owner);
        box.Index([new(new(-Half), Vector3.UnitZ), new(new(Half), Vector3.UnitZ),
            new(new(Half, -Half, Half), Vector3.UnitZ)], [0, 1, 2]);
        using var unknown = new TestMesh(owner);
        using var panel = new Probe(owner);
        var scene = new Scene();
        var part = scene.Add(box);
        var identity = Matrix4x4.Identity;
        foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        foreach (int sign in new[] { -1, 1 })
        {
            var edge = new Vector3(0, 0, 0.5f) + axis * sign * (axis.Z == 0 ? 1 + Half : 0.5f + Half);
            part.Position = edge;
            panel.Draw(scene, identity, part);
            Check(panel.VisibleParts == 1 && panel.First == 1);
            part.Position += axis * sign * 0.01f;
            panel.Draw(scene, identity, part);
            Check(panel.CulledParts == 1 && panel.First == 0);
        }
        panel.Draw(scene, identity, part, false);
        Check(panel.VisibleParts == 1 && panel.BoundsVisited == 0);
        panel.Draw(scene, identity, part);
        Check(panel.CulledParts == 1);
        part.Mesh = unknown;
        panel.Draw(scene, identity, part);
        Check(panel.VisibleParts == 1 && panel.First == 1);
        part.Mesh = null;
        panel.Draw(scene, identity, part);
        Check(panel.VisibleParts == 0 && panel.CulledParts == 0);
        part.Mesh = box;
        part.Position = new(4, 0, 0.5f);
        panel.Draw(scene, identity, part, pose: Matrix4x4.CreateTranslation(-4, 0, 0));
        Check(panel.First == 1);
        panel.Draw(scene, identity, part);
        Check(panel.First == 0 && part.IsVisible);
        panel.Draw(scene, Matrix4x4.CreateTranslation(-4, 0, 0), part);
        Check(panel.First == 1 && panel.Nodes[0] == part);

        CompareViews(owner, box);
        ContiguousReplay(owner, box);
        GroupedReplay(owner, box);
        PoseReplay(owner, box, warmup: true);
        PoseReplay(owner, box, warmup: false);
        CheckTriangles(owner);
        Console.WriteLine("Frustum planes, two moving views, group selection and original triangle indices passed.");
    }

    private static void GroupedReplay(object owner, Mesh centered)
    {
        const int count = 68;
        // Exercise every position of the first group, plus the scalar tail.
        for (int lane = 0; lane < 4; ++lane)
        {
            var scene = new Scene(count);
            using var panel = new Probe(owner);
            var nodes = new SceneNode[count];
            for (int i = 0; i < count; ++i)
                nodes[i] = scene.Add(centered).Position(0, 0, 0.5f);
            panel.Draw(scene, Matrix4x4.Identity);
            for (int i = 0; i < count - 1; ++i)
            {
                nodes[i].Position = new(0, 0.25f, 0.5f);
                if (i == lane) nodes[i].Position = new(1.125f, 0, 0.5f);
                if (i == 9) nodes[i].Position = new(0, 0, 0.5f);
            }
            panel.Draw(scene, Matrix4x4.Identity);
            Check(panel.CommandsVisited == count - 1 && panel.BoundsVisited == count - 1);
            Check(panel.Changes == count - 2 && panel.VisibleParts == count);
            for (int i = 0; i < count; ++i)
                nodes[i].Position = new(i == lane ? 3 : 0, -0.25f, 0.5f);
            panel.Draw(scene, Matrix4x4.Identity);
            Check(panel.VisibleParts == count - 1 && panel.Nodes[lane] == nodes[^1]);
            Check(panel.BoundsVisited == count && panel.Snapshots == 1);
        }
    }

    private static void ContiguousReplay(object owner, Mesh centered)
    {
        // The 67 edits straddle the end of the 262-entry journal on frame two.
        const int count = 130, batch = 67;
        var scene = new Scene(count);
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i)
            nodes[i] = scene.Add(centered).Position(0, 0, 0.5f);
        using var panel = new Probe(owner);
        panel.Draw(scene, Matrix4x4.Identity);
        for (int frame = 1; frame <= 12; ++frame)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < batch; ++i)
            {
                int index = (i * 37 + frame) % count;
                nodes[index].Position = new(frame * 0.01f, 0, 0.5f);
            }
            panel.Draw(scene, Matrix4x4.Identity);
            if (frame > 2) Check(GC.GetAllocatedBytesForCurrentThread() == before);
            Check(panel.Snapshots == 1 && panel.VisibleParts == count);
            Check(panel.BoundsVisited == batch && panel.CommandsVisited == batch);
        }

        // A center outside the plane can still overlap. Reject a later part,
        // then update the last command after it has moved to the rejected slot.
        for (int i = 0; i < count; ++i)
            nodes[i].Position = new(i == 17 ? 1.125f : i == 53 ? 3 : 0, 0.1f, 0.5f);
        panel.Draw(scene, Matrix4x4.Identity, nodes[^1]);
        Check(panel.VisibleParts == count - 1 && panel.BoundsVisited == count);
        Check(panel.Nodes.Contains(nodes[17]) && !panel.Nodes.Contains(nodes[53]));
        Check(panel.First == 54 && panel.Nodes[53] == nodes[^1] && panel.Snapshots == 1);
    }

    private static void PoseReplay(object owner, Mesh centered, bool warmup)
    {
        // An offset local box can move completely outside while its pivot
        // remains in view. A center just beyond a plane can still overlap.
        using var offset = new TestMesh(owner);
        offset.Index([new(new(1.75f, -Half, 0), Vector3.UnitZ), new(new(2.25f, -Half, 0), Vector3.UnitZ),
            new(new(2, Half, 0), Vector3.UnitZ)], [0, 1, 2]);
        const int count = 257;
        var scene = new Scene(count + 1);
        var root = scene.Group();
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; ++i)
            nodes[i] = root.Add(centered).Position(0, 0, 0.5f);
        using var panel = new Probe(owner);
        panel.Draw(scene, Matrix4x4.Identity);
        // Replace a visible mesh in place, preserving contiguous slot indices.
        nodes[0].Position = new(-2, 0, 0.5f);
        nodes[0].Mesh = offset;
        panel.Draw(scene, Matrix4x4.Identity);
        Check(panel.Nodes.Count == count);
        var order = Enumerable.Range(0, count).ToArray();
        var random = new Random(4096);
        var budget = new PoseAllocationCheck(nameof(PoseReplay), warmup);
        for (int frame = -PoseAllocationCheck.SetupFrames; frame < budget.Frames; ++frame)
        {
            random.Shuffle(order);
            long start = GC.GetAllocatedBytesForCurrentThread();
            int step = (frame + PoseAllocationCheck.SetupFrames) % 4;
            foreach (int i in order)
            {
                float x = i == 0 ? (step == 0 ? 0 : step == 1 ? -0.875f : -2) :
                    step == 2 && i % 3 == 0 ? 3 : 0;
                var p = new Vector3(x, frame * 0.001f, 0.5f);
                if (step < 2) nodes[i].Position = p;
                else nodes[i].Transform = new(p, Quaternion.Identity, new(1, -1, 1));
            }
            long updated = GC.GetAllocatedBytesForCurrentThread();
            panel.Draw(scene, Matrix4x4.Identity);
            budget.Verify(frame, updated - start, GC.GetAllocatedBytesForCurrentThread() - updated);
            Check(panel.Snapshots == 1 && panel.BoundsVisited == count);
            int visible = 0;
            for (int i = 0; i < count; ++i)
            {
                bool expected = i == 0 ? step != 0 : step != 2 || i % 3 != 0;
                Check(panel.Nodes.Contains(nodes[i]) == expected);
                if (expected) ++visible;
            }
            Check(panel.VisibleParts == visible && panel.Nodes.Count == visible);
        }

        budget.Report();

        // Start with an empty command buffer and force repeated growth in a
        // single replay. Later writes must follow the post-swap locations.
        using var empty = new Probe(owner);
        foreach (int i in order) nodes[i].Position = new(5, 0, 0.5f);
        empty.Draw(scene, Matrix4x4.Identity);
        Check(empty.VisibleParts == 0);
        foreach (int i in order) nodes[i].Position = new(i == 0 ? -2 : 0, 0, 0.5f);
        empty.Draw(scene, Matrix4x4.Identity);
        Check(empty.Snapshots == 1 && empty.VisibleParts == count);
    }

    private static void CompareViews(object owner, Mesh box)
    {
        var scene = new Scene(200);
        var root = scene.Group();
        var group = root.Group();
        var parts = new SceneNode[192];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = (i % 3 == 0 ? root : group).Add(box).Position(i % 16 - 8, i / 16 - 6, i % 5);
        using var a = new Probe(owner);
        using var b = new Probe(owner);
        for (int frame = 0; frame < 100; ++frame)
        {
            float t = frame * 0.17f;
            group.Position = new(MathF.Sin(t), 0, 0);
            group.Rotation = Quaternion.CreateFromYawPitchRoll(t, 0.3f, 0);
            group.Scale = new(-1.2f, 0.8f, 1);
            group.Visible = frame % 11 != 1;
            parts[frame].Visible = frame % 3 != 1;
            if (frame == 30)
            {
                parts[1].Remove();
                parts[1] = group.Add(box).Position(0, 0, 2);
            }
            if (frame == 42) parts[2].Reparent(root);

            var eye = new Vector3(MathF.Cos(t) * 7, 3, MathF.Sin(t) * 7);
            var view = Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY);
            Verify(a, view * Matrix4x4.CreatePerspectiveFieldOfView(0.8f, 1.2f, 1, 12), group);
            if (frame % 5 == 0) Verify(b, view * Matrix4x4.CreateOrthographic(6, 4, 2, 10), root);
        }

        void Verify(Probe panel, Matrix4x4 camera, SceneNode selected)
        {
            panel.Draw(scene, camera, selected);
            int shown = 0;
            foreach (var node in parts)
            {
                bool visible = panel.Nodes.Contains(node);
                if (!node.IsVisible) { Check(!visible); continue; }
                shown++;
                float slack = ClipMargin(node.WorldMatrix, camera);
                Check(visible ? slack >= -0.0002f : slack < 0);
            }
            Check(panel.Nodes.Count == panel.VisibleParts && panel.Nodes.Distinct().Count() == panel.VisibleParts);
            Check(panel.CulledParts + panel.VisibleParts == shown);
            for (int i = 0; i < panel.Nodes.Count; i++)
                Check((i + 1 >= panel.First && i + 1 <= panel.Last) ==
                    (selected == root || panel.Nodes[i].Parent == selected));
        }
    }

    // Independent reference. Enclose all eight transformed corners, then project
    // the new box's corners and retain the largest signed distance to each plane.
    private static float ClipMargin(in Matrix4x4 world, in Matrix4x4 camera)
    {
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            var p = Vector3.Transform(Corner(i, new(-Half), new(Half)), world);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        Span<float> margins = stackalloc float[6];
        margins.Fill(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            var p = Vector4.Transform(new Vector4(Corner(i, min, max), 1), camera);
            margins[0] = MathF.Max(margins[0], p.W + p.X);
            margins[1] = MathF.Max(margins[1], p.W - p.X);
            margins[2] = MathF.Max(margins[2], p.W + p.Y);
            margins[3] = MathF.Max(margins[3], p.W - p.Y);
            margins[4] = MathF.Max(margins[4], p.Z);
            margins[5] = MathF.Max(margins[5], p.W - p.Z);
        }
        float result = float.PositiveInfinity;
        foreach (float margin in margins) result = MathF.Min(result, margin);
        return result;

        static Vector3 Corner(int i, Vector3 lo, Vector3 hi) =>
            new((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z);
    }

    private static void CheckTriangles(object owner)
    {
        const int count = 1024;
        var vertices = new Vertex[count * 3];
        var indices = new uint[vertices.Length];
        for (int i = 0; i < count; ++i)
        {
            int x = (count - i) * 2;
            vertices[3 * i] = new(new(x, 0, 0), Vector3.UnitZ);
            vertices[3 * i + 1] = new(new(x + 1, 0, 0), Vector3.UnitZ);
            vertices[3 * i + 2] = new(new(x, 1, 0), Vector3.UnitZ);
        }
        for (uint i = 0; i < indices.Length; ++i) indices[i] = i;
        // Check the sort workspace on both sides of a leaf or level boundary.
        foreach (int length in new[] { 8, 9, 15, 16, 17, 63, 65, 127, 257, 513, 1023 })
        {
            using var subset = new TestMesh(owner);
            subset.Index(vertices, indices[..(3 * length)]);
            var partialScene = new Scene();
            partialScene.Add(subset);
            for (int i = 0; i < length; ++i)
                Check(partialScene.Pick(new((count - i) * 2 + 0.25f, 0.25f, 1), -Vector3.UnitZ)?.Triangle == i);
        }

        using var mesh = new TestMesh(owner);
        mesh.Index(vertices, indices);
        Check(mesh.PickBytes <= count * 64L);
        var scene = new Scene();
        var part = scene.Add(mesh);
        part.Scale = new(-1, 1, 1);
        using var panel = new Probe(owner);
        panel.Draw(scene, Matrix4x4.Identity);
        Check(panel.CulledParts == 1);
        for (int i = 0; i < count; ++i)
        {
            var hit = scene.Pick(new(-(count - i) * 2 - 0.25f, 0.25f, 1), -Vector3.UnitZ);
            Check(hit is { Distance: 1 } value && value.Triangle == i && value.Node == part);
        }
    }

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
    {
        if (!ok) throw new InvalidOperationException(expression);
    }
}
