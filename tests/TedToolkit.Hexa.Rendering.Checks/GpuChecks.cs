using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.SDL3;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;
using TedToolkit.Hexa.UI;
using Backend = Hexa.NET.ImGui.Backends.SDL3;

internal static unsafe class GpuChecks
{
    internal static void Run(string driver, Vertex[] vertices, uint[] indices)
    {
        Require(SDL.Init((uint)SDLInitFlags.Video));
        try
        {
            using var device = new GpuDevice(driver: driver);
            using var mesh = device.CreateMesh(vertices, indices);
            Array.Clear(vertices);
            Array.Clear(indices);
            using var panel = device.CreateTarget();
            using var foreign = new TestMesh(device);
            using (var rejected = device.CreateTarget())
            {
                using var scene = rejected.Begin(16, 16, Matrix4x4.Identity, Vector4.Zero);
                var blocked = false;
                try { scene.Mesh(foreign).Draw(); }
                catch (ArgumentException) { blocked = true; }
                Require(blocked);
            }
            var front = Matrix4x4.CreateTranslation(0, 0, -0.25f);
            const int size = 128;
            for (var i = 0; i < 4; i++)
            {
                var extent = i == 3 ? size * 2 : size;
                using (var scene = panel.Begin(extent, extent, Matrix4x4.Identity, Vector4.UnitW))
                {
                    if (i != 2)
                    {
                        scene.Mesh(mesh).Transform(front).Color(Vector4.UnitX).Draw();
                        scene.Mesh(mesh).Color(Vector4.UnitY).Draw();
                    }
                }
                Require(panel.PassCount == (i == 0 ? 1 : i));
                Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
                Pixel(device.Renderer, extent / 2, i != 2);
                Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
            }
            VerifyLighting(device, mesh);
            VerifyWindow(device, mesh);
            var expectedBytes = vertices.Length * sizeof(Vertex) + indices.Length * sizeof(uint);
            Require(device.UploadCount == 1 && device.UploadedBytes == expectedBytes);
            VerifyInstances(device, mesh);
            VerifySparseUpdates(device, mesh);
            VerifyCube(device, mesh);
            VerifyCulling(device);
            VerifyScatter(device);
            FaceChecks.Gpu(device);
            Console.WriteLine($"{driver} depth, clear, resize, first-frame image, orbit, zoom, AA and 1024 UI frames passed. Instancing, selection, UV, IBL and 1024 changing frames at 0 B/frame.");
        }
        finally { SDL.Quit(); }
    }

    private static void VerifyScatter(GpuDevice device)
    {
        const int side = 32, count = side * side, size = side * 8, edits = 129;
        using var mesh = device.CreateMesh(
            [new Vertex(new(-0.8f, -0.8f, 0.5f), Vector3.UnitZ),
             new Vertex(new(0.8f, -0.8f, 0.5f), Vector3.UnitZ),
             new Vertex(new(0, 0.8f, 0.5f), Vector3.UnitZ)], [0, 1, 2],
            [Vector2.Zero, Vector2.UnitX, Vector2.UnitY]);
        using var maps = device.CreateMaps(1, 1, [255, 100, 64, 255]);
        using var target = device.CreateTarget();
        var scene = new Scene(count);
        var nodes = new SceneNode[count];
        var order = Enumerable.Range(0, count / 2).ToArray();
        var random = new Random(1234);
        var camera = Matrix4x4.CreateTranslation(1 - side, 1 - side, 0) * Matrix4x4.CreateScale(1f / side, 1f / side, 1);
        for (int i = 0; i < count; ++i)
            nodes[i] = scene.Add(mesh).Position(2 * (i % side), 2 * (i / side), 0)
                .Material(Material.Simple(Vector4.One).WithMaps((i & 1) == 0 ? null : maps));

        var red = Material.Simple(Vector4.UnitX);
        var blue = Material.Simple(Vector4.UnitZ);
        var paint = Material.Paint(Vector3.One).WithMaps(maps);
        var metal = Material.Metal(new Vector3(0.2f, 0.8f, 1)).WithMaps(maps);
        Draw(target);
        for (int frame = -16; frame < 128; frame++)
        {
            random.Shuffle(order);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long bytes = target.InstanceBytes, ranges = target.InstanceRanges, records = target.InstancesEncoded;
            int mapped = (frame & 1) == 0 ? edits : 1;
            for (int j = 0; j < edits; ++j)
            {
                int index = 2 * order[j];
                nodes[index].Material = nodes[index].Material == red ? blue : red;
                if (j < mapped) nodes[index + 1].Material = nodes[index + 1].Material == paint ? metal : paint;
            }
            Draw(target);
            if (frame < 0) continue;
            Require(GC.GetAllocatedBytesForCurrentThread() == before);
            Require(target.InstancesEncoded == records + edits + mapped && target.DrawCalls == 2);
            Require(target.InstanceRanges - ranges == (mapped == 1 ? 2 : 1));
            Require(target.InstanceBytes - bytes == edits * 32 + (mapped == 1 ? 128 : edits * 32));
            if (frame is 0 or 1 or 127) Compare();
        }

        // Map migration and mixed pose/material edits require full records.
        nodes[0].Material = Material.Simple(Vector4.UnitX).WithMaps(maps);
        for (int i = 2; i < count; i += 4) nodes[i].Material = Material.Simple(Vector4.UnitY);
        long moved = target.InstanceBytes;
        Draw(target);
        Require(target.InstanceBytes - moved >= count / 4 * 128);
        Compare();
        nodes[1].Position = new Vector3(2.25f, 0, -0.1f);
        for (int i = 2; i < count; i += 4) nodes[i].Material = Material.Simple(Vector4.UnitZ);
        Draw(target);
        Compare();
        // Recheck offsets after the swap-removal from the first batch.
        for (int i = 2; i < count; i += 4) nodes[i].Material = red;
        long patched = target.InstanceBytes;
        Draw(target);
        Require(target.InstanceBytes - patched == count / 4 * 32);
        Compare();
        // Rotate mapped parts with a nonuniform scale, then update just the W
        // lanes. Both passes must preserve tokens, colors and unrelated parts.
        for (int frame = -16; frame < 128; ++frame)
        {
            random.Shuffle(order);
            bool translation = (frame & 1) != 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long bytes = target.InstanceBytes, ranges = target.InstanceRanges, records = target.InstancesEncoded;
            for (int j = 0; j < edits; ++j)
            {
                int index = 2 * order[j] + 1;
                var p = new Vector3(2 * (index % side), 2 * (index / side), (frame + 17) / 1024f);
                if (translation) nodes[index].Position = p;
                else
                {
                    var scale = new Vector3(j % 2 == 0 ? -0.75f : 0.75f, 0.9f, j == 0 ? 0 : 0.5f);
                    var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, (frame + 17) / 400f);
                    nodes[index].Transform = new Transform(p, rotation, scale);
                }
            }
            Draw(target);
            if (frame < 0) continue;
            Require(GC.GetAllocatedBytesForCurrentThread() == before);
            Require(target.InstanceRanges == ranges + 1 && target.InstancesEncoded == records + edits);
            Require(target.InstanceBytes - bytes == edits * (translation ? 16 : 64));
            if (frame is 0 or 1 or 126 or 127) Compare();
        }
        Console.WriteLine("Material and pose scatter, tokens, mapped batches, mixed copies and migration passed at 0 B.");

        void Draw(GpuTarget panel)
        {
            using var view = panel.Begin(size, size, camera, Vector4.UnitW, culling: false);
            view.Draw(scene);
            view.Outline(nodes[2 * order[0]]).Color(Vector4.UnitX).Width(1).Draw();
        }

        void Compare()
        {
            using var reference = device.CreateTarget();
            Draw(reference);
            var expected = new int[size * size];
            ReadPixels(reference, true);
            ReadPixels(target, false);

            void ReadPixels(GpuTarget panel, bool capture)
            {
                Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
                var surface = SDL.RenderReadPixels(device.Renderer, default);
                Require(!surface.IsNull);
                try
                {
                    for (int i = 0; i < expected.Length; ++i)
                    {
                        byte r, g, b, a;
                        Require(SDL.ReadSurfacePixel(surface, i % size, i / size, &r, &g, &b, &a));
                        int pixel = r << 16 | g << 8 | b;
                        if (capture) expected[i] = pixel;
                        else Require(expected[i] == pixel);
                    }
                }
                finally
                {
                    SDL.DestroySurface(surface);
                    Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
                }
            }
        }
    }

    private static void VerifyCulling(GpuDevice device)
    {
        const int size = 64;
        using var mesh = device.CreateMesh(
            [new Vertex(new(-0.8f, -0.8f, 0.5f), Vector3.UnitZ),
             new Vertex(new(0.8f, -0.8f, 0.5f), Vector3.UnitZ),
             new Vertex(new(0, 0.8f, 0.5f), Vector3.UnitZ)], [0, 1, 2], pickable: false);
        Require(mesh.PickBytes == 0);
        var scene = new Scene();
        scene.Add(mesh).Material(Material.Simple(Vector4.UnitX));
        scene.Add(mesh).Position(4, 0, 0).Material(Material.Simple(Vector4.UnitY));
        using var panel = device.CreateTarget();
        using var reference = device.CreateTarget();
        var pixels = new int[size * size];
        foreach (int x in new[] { 0, 4, 8, 4, 0 })
        {
            var camera = Matrix4x4.CreateTranslation(-x, 0, 0);
            Compare(reference, false);
            Compare(panel, true);
            Require(panel.VisibleParts == (x == 8 ? 0 : 1) && reference.VisibleParts == 2);
            int center = pixels[(size + 1) * (size / 2)];
            Require(x == 8 ? center == 0 : x == 0 ? center >> 16 > (center >> 8 & 255) :
                center >> 16 < (center >> 8 & 255));

            void Compare(GpuTarget target, bool cull)
            {
                using (var frame = target.Begin(size, size, camera, Vector4.UnitW, culling: cull))
                    frame.Draw(scene);
                Require(SDL.SetRenderTarget(device.Renderer, target.Texture));
                var surface = SDL.RenderReadPixels(device.Renderer, default);
                Require(!surface.IsNull);
                try
                {
                    for (int i = 0; i < pixels.Length; ++i)
                    {
                        byte r, g, b, a;
                        Require(SDL.ReadSurfacePixel(surface, i % size, i / size, &r, &g, &b, &a));
                        int pixel = r << 16 | g << 8 | b;
                        if (cull) Require(pixels[i] == pixel);
                        else pixels[i] = pixel;
                    }
                }
                finally
                {
                    SDL.DestroySurface(surface);
                    Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
                }
            }
        }
    }

    private static void VerifySparseUpdates(GpuDevice device, Mesh mesh)
    {
        const int count = 1024;
        const int stride = 128;
        using var panel = device.CreateTarget();
        var scene = new Scene();
        var nodes = new SceneNode[count];
        for (int i = 0; i < count; i++)
            nodes[i] = scene.Add(mesh).Position(i * 2, 0, 0);
        var red = Material.Simple(Vector4.UnitX);
        var green = Material.Simple(Vector4.UnitY);
        void Submit()
        {
            using var view = panel.Begin(64, 64, Matrix4x4.Identity, Vector4.UnitW, culling: false);
            view.Draw(scene);
        }

        Submit();
        Require(panel.InstanceRanges == 1 && panel.InstanceBytes == count * stride);
        long encoded = panel.InstancesEncoded;
        nodes[1].Material = red;
        nodes[2].Material = green;
        Submit();
        Require(panel.InstanceRanges == 2 && panel.InstancesEncoded == encoded + 2);
        for (int i = -128; i < 1024; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long bytes = panel.InstanceBytes, ranges = panel.InstanceRanges, uploads = panel.InstanceUploads;
            encoded = panel.InstancesEncoded;
            nodes[0].Material = (i & 1) == 0 ? red : green;
            nodes[^1].Position = new Vector3(4, i & 1, 0);
            Submit();
            if (i >= 0)
            {
                Require(GC.GetAllocatedBytesForCurrentThread() == before);
                Require(panel.CommandsVisited == 2 && panel.InstancesEncoded == encoded + 2);
                Require(panel.InstanceRanges == ranges + 2 && panel.InstanceBytes == bytes + 2 * stride);
                Require(panel.InstanceUploads == uploads + 1 && panel.DrawCalls == 1);
            }
        }
        Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
        Require((Read(device.Renderer, 32) & 0xff00) != 0);
        Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
        Require(nodes[0].Material == green && nodes[1].Material == red && nodes[2].Material == green);
        long sharedBytes = panel.InstanceBytes;
        nodes[0].Material = red;
        Submit();
        Require(nodes[2].Material == green && panel.CommandsVisited == 1 && panel.InstanceBytes == sharedBytes + stride);
        var passes = panel.PassCount;
        nodes[0].Material = nodes[1].Material;
        Submit();
        Require(panel.CommandsVisited == 0 && panel.PassCount == passes);

        // Recolor an entire batch with shared animated finishes. Every record
        // changes, but contiguous instance data needs only one transfer range.
        const int finishes = 128;
        var order = Enumerable.Range(0, count).ToArray();
        var random = new Random(42);
        for (int frame = -32; frame < 1024; ++frame)
        {
            random.Shuffle(order);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long bytes = panel.InstanceBytes, ranges = panel.InstanceRanges, uploads = panel.InstanceUploads;
            encoded = panel.InstancesEncoded;
            foreach (int i in order)
            {
                float roughness = ((frame + i) & (finishes - 1)) / (float)finishes;
                nodes[i].Material = Material.Metal(Vector3.One, roughness);
            }
            Submit();
            if (frame < 0) continue;
            Require(GC.GetAllocatedBytesForCurrentThread() == before);
            Require(panel.CommandsVisited == count && panel.InstancesEncoded == encoded + count);
            Require(panel.InstanceRanges == ranges + 1 && panel.InstanceBytes == bytes + count * stride);
            Require(panel.InstanceUploads == uploads + 1 && panel.DrawCalls == 1);
        }
        Console.WriteLine("1024 bulk GPU frames with 1024 shuffled recolors, one 128 KiB range and 0 B GC.");

        // Translations preserve caller order. A complete shuffled group still
        // uses one direct transfer and no temporary sort buffer.
        for (int frame = -4; frame < 64; ++frame)
        {
            random.Shuffle(order);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long bytes = panel.InstanceBytes, ranges = panel.InstanceRanges;
            foreach (int index in order) nodes[index].Position += new Vector3(0, 0.001f, 0);
            Submit();
            if (frame >= 0) Require(GC.GetAllocatedBytesForCurrentThread() == before);
            Require(panel.InstanceRanges == ranges + 1 && panel.InstanceBytes == bytes + count * stride);
        }

        encoded = panel.InstancesEncoded;
        nodes[0].Visible = false;
        Submit();
        Require(panel.InstancesEncoded == encoded + 1 && panel.DrawCalls == 1);
        nodes[0].Visible = true;
        nodes[1].Remove();
        var replacement = scene.Add(mesh).Position(2, 0, 0);
        Submit();
        Require(panel.CommandsVisited <= 3 && panel.DrawCalls == 1);
        replacement.Mesh = null;
        Submit();
        Require(panel.CommandsVisited <= 1);
        device.WaitIdle();
        Console.WriteLine("1024 sparse GPU frames with 1024 parts, two ranges, 256 B transferred and 0 B GC.");
    }

    private static void VerifyCube(GpuDevice device, Mesh mesh)
    {
        // A small in-memory KTX2 fixture with two levels in smallest-first storage order.
        // Positive Z is red at the base and green at the roughest level. Other faces are blue.
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = folder.FullName;
            var diffuse = Path.Combine(path, "diffuse.ktx2");
            var specular = Path.Combine(path, "specular.ktx2");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Studio", "brdf.png"), Path.Combine(path, "brdf.png"));
            using (var writer = new BinaryWriter(File.Create(specular)))
            {
                writer.Write(new byte[] { 0xab, 75, 84, 88, 32, 50, 48, 0xbb, 13, 10, 26, 10 });
                foreach (var field in new[] { 97, 2, 2, 2, 0, 0, 6, 2, 0 }) writer.Write(field);
                writer.Write(new byte[32]);
                foreach (var field in new long[] { 176, 192, 192, 128, 48, 48 }) writer.Write(field);
                foreach (int area in new[] { 1, 4 })
                for (int face = 0; face < 6; ++face)
                for (int i = 0; i < area; ++i)
                {
                    writer.Write((Half)(face == 4 && area == 4 ? 2 : 0));
                    writer.Write((Half)(face == 4 && area == 1 ? 2 : 0));
                    writer.Write((Half)(face != 4 ? 2 : 0));
                    writer.Write((Half)1);
                }
            }
            File.Copy(specular, diffuse);
            using var env = device.LoadEnvironment(path);
            using var target = device.CreateTarget();
            var camera = new OrbitCamera();
            int Color(float roughness)
            {
                // Use an odd extent to sample exactly along +Z, even for the one-texel cube level.
                using (var frame = target.Begin(65, 65, camera.Project(1), Vector4.UnitW, Lighting.Custom with { EnvironmentMap = env }))
                    frame.Mesh(mesh).Material(Material.Metal(Vector3.One, roughness)).Draw();
                Require(SDL.SetRenderTarget(device.Renderer, target.Texture));
                var rgb = Read(device.Renderer, 32);
                Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
                return rgb;
            }
            var smooth = Color(0);
            var rough = Color(1);
            Console.WriteLine($"Cube +Z smooth {smooth:X6}, rough {rough:X6}");
            Require((smooth >> 16) > (smooth >> 8 & 255) && (smooth & 255) == 0);
            Require((rough >> 8 & 255) > (rough >> 16) && (rough & 255) == 0);
            File.WriteAllBytes(specular, [0, 1, 2]);
            var rejected = false;
            try { using var invalid = device.LoadEnvironment(path); }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected);
        }
        finally { folder.Delete(recursive: true); }
    }

    private static void VerifyInstances(GpuDevice device, Mesh mesh)
    {
        const int size = 128;
        var path = Path.Combine(AppContext.BaseDirectory, "Studio");
        using var env = device.LoadEnvironment(path);
        using var maps = device.CreateMaps(1, 1, [255, 0, 0, 255]);
        using var paint = device.LoadMaps(Path.Combine(path, "paint.png"), Path.Combine(path, "normal.png"), Path.Combine(path, "orm.png"));
        using var uv = device.CreateMesh([
            new(new(-0.8f, -0.8f, 0.5f), Vector3.UnitZ), new(new(0.8f, -0.8f, 0.5f), Vector3.UnitZ),
            new(new(0, 0.8f, 0.5f), Vector3.UnitZ)], [0, 1, 2], [Vector2.Zero, Vector2.UnitX, Vector2.UnitY]);
        Require(uv.HasUV && !mesh.HasUV && device.UploadedBytes == 84 + 108);
        using var panel = device.CreateTarget();
        using (var invalid = panel.Begin(size, size, Matrix4x4.Identity, Vector4.Zero))
        {
            bool rejected = false;
            try { invalid.Mesh(mesh).Material(Material.Paint(Vector3.One).WithMaps(maps)).Draw(); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected);
        }
        var scene = new Scene();
        var front = scene.Add(uv).Position(0, 0, -0.1f).Material(Material.Simple(Vector4.One).WithMaps(maps));
        var behind = scene.Add(mesh);
        for (int i = 1; i < 8; ++i) scene.Add(mesh).Position(i * 2, 0, 0);
        var pointer = new PanelPointer(new(0.5f), false);
        var lights = Lighting.Custom with { EnvironmentMap = env, EnvironmentIntensity = 1 };

        void Submit(SceneNode selected)
        {
            using var frame = panel.Begin(size, size, Matrix4x4.Identity, Vector4.UnitW, lights, pointer, culling: false);
            Require(frame.Pick(scene)?.Node == front);
            frame.Draw(scene);
            if (selected.IsAlive) frame.Outline(selected).Width(4).Color(new(0, 1, 0, 1)).Draw();
        }

        int CountGreen()
        {
            Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
            Pixel(device.Renderer, size / 2, true);
            var surface = SDL.RenderReadPixels(device.Renderer, default);
            Require(!surface.IsNull);
            var count = 0;
            try
            {
                byte r, g, b, a;
                for (int x = 0; x < size; ++x)
                {
                    Require(SDL.ReadSurfacePixel(surface, x, size / 2, &r, &g, &b, &a));
                    if (g == 255 && r == 0 && b == 0) count++;
                }
            }
            finally { SDL.DestroySurface(surface); }
            Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
            return count;
        }

        Submit(default);
        Require(CountGreen() == 0);
        Submit(behind);
        Require(CountGreen() == 0);
        Submit(front);
        Require(CountGreen() > 0);
        Require(panel.DrawCalls == 2 && panel.InstanceBytes == 9 * 128 && panel.InstanceUploads == 1);
        Require(panel.CompositeCount == 4 && panel.PassCount == 2);
        var physical = Material.Paint(Vector3.One).WithMaps(paint);
        front.Material = physical;
        Submit(default);
        Require(panel.InstanceBytes == 9 * 128 + 128);
        Require(SDL.SetRenderTarget(device.Renderer, panel.Texture));
        Require(Read(device.Renderer, size / 2) != 0);
        Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
        for (int i = -128; i < 1024; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            front.Position((i & 1) * 0.02f, 0, -0.1f);
            behind.Visible = (i & 2) != 0;
            Submit((i & 4) == 0 ? front : behind);
            if (i >= 0) Require(GC.GetAllocatedBytesForCurrentThread() == before);
        }
        behind.Visible = true;
        front.Position = new(0, 0, -0.1f);
        var other = scene.Add(uv).Position(4, 0, 0).Material(physical);
        Submit(default);
        Require(panel.DrawCalls == 2);
        for (int i = -32; i < 1024; ++i)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long encodes = panel.InstancesEncoded;
            other.Material = (i & 1) == 0 ? physical.WithMaps(maps) : physical;
            Submit(front);
            if (i >= 0)
            {
                Require(GC.GetAllocatedBytesForCurrentThread() == before);
                Require(front.Material == physical && panel.CommandsVisited == 1);
                Require(panel.DrawCalls == ((i & 1) == 0 ? 3 : 2));
                Require(panel.InstancesEncoded == encodes + 1);
            }
        }
        Require(device.UploadCount == 2);
        device.WaitIdle();
    }

    private static void VerifyLighting(GpuDevice device, Mesh mesh)
    {
        using var target = device.CreateTarget();
        var camera = new OrbitCamera();
        var scene = new Scene();
        var material = Material.Paint(Vector3.One);
        var part = scene.Add(mesh).Material(material);
        scene.Lights.Add(Light.Directional(Vector3.UnitZ, Vector3.UnitX, 1));
        var dark = Lighting.Custom with { EnvironmentIntensity = 0 };

        int Draw()
        {
            using (var frame = target.Begin(128, 128, camera.Project(1), Vector4.UnitW, dark))
                frame.Draw(scene);
            Require(SDL.SetRenderTarget(device.Renderer, target.Texture));
            var pixel = Read(device.Renderer, 64);
            Require(SDL.SetRenderTarget(device.Renderer, default(SDLTexturePtr)));
            return pixel;
        }

        int red = Draw();
        Require(red > 0 && (red & 0xffff) == 0);
        Require(Draw() == red && target.PassCount == 1);
        scene.Lights[0] = Light.Point(new(0, 0, 2), Vector3.UnitY, 2, 6);
        int green = Draw();
        Require((green & 0xff00) != 0 && (green & 0xff00ff) == 0);
        part.Material = Material.Paint(Vector3.One, 0.9f);
        Require(Draw() != green && target.PassCount == 3);
        scene.Lights.Clear();
        Require(Draw() == 0 && target.PassCount == 4);
    }

    private static void VerifyWindow(GpuDevice device, Mesh mesh)
    {
        const int size = 256;
        var output = SDL.CreateTexture(device.Renderer, SDLPixelFormat.Rgba32, SDLTextureAccess.Target, size, size);
        Require(!output.IsNull && SDL.SetRenderTarget(device.Renderer, output));
        var context = ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new(size, size);
        Backend.ImGuiImplSDL3.SetCurrentContext(context);
        var renderer = (Backend.SDLRenderer*)device.Renderer.Handle;
        Require(Backend.ImGuiImplSDL3.SDLRenderer3Init(renderer));
        using var panel = new Viewport(device);
        int clicks = 0;
        try
        {
            for (var i = -128; i < 1024; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                if (i >= 0) panel.Camera.Yaw = (i & 1) * 0.02f;
                SubmitInputFrame(physical: i >= 0);
                if (i >= 0) Require(GC.GetAllocatedBytesForCurrentThread() == before);
                if (i == -128) Pixel(device.Renderer, size / 2, true);
                if (i == -1) Require(panel.PassCount == 1);
            }
            Require(panel.PassCount == 1025);
            var initial = panel.Camera;
            io.AddMousePosEvent(size / 2, size / 2);
            SubmitInputFrame();
            io.AddMouseButtonEvent(0, true);
            SubmitInputFrame();
            io.AddMousePosEvent(size / 2 + 30, size / 2 + 10);
            SubmitInputFrame();
            Require(panel.Camera.Yaw != initial.Yaw && panel.Camera.Pitch != initial.Pitch);
            io.AddMouseButtonEvent(0, false);
            SubmitInputFrame();
            Require(clicks == 0);
            io.AddMouseButtonEvent(0, true);
            SubmitInputFrame();
            io.AddMouseButtonEvent(0, false);
            SubmitInputFrame();
            Require(clicks == 1);
            io.AddMouseWheelEvent(0, 1);
            SubmitInputFrame();
            Require(panel.Camera.Distance < initial.Distance);
            var beforeResize = panel.PassCount;
            SubmitInputFrame(true);
            SubmitInputFrame(true);
            Require(panel.PassCount == beforeResize + 1);
            panel.Camera = new OrbitCamera();
            var assembly = new Scene();
            var active = assembly.Add(mesh);
            var sibling = assembly.Add(mesh).Position(-1, 0, 0);
            var selection = new SceneSelection(assembly);
            selection.Select(active);
            var uploads = device.UploadCount;
            io.ConfigInputTrickleEventQueue = false;
            io.AddMousePosEvent(170, 128);
            EditorFrame();
            io.AddMouseButtonEvent(0, true);
            EditorFrame();
            io.AddMousePosEvent(198, 128);
            EditorFrame();
            io.AddMouseButtonEvent(0, false);
            EditorFrame();
            Require(active.Position.X > 0 && sibling.Position.X == -1 && panel.Camera.Yaw == 0);
            io.AddMousePosEvent(15, 15);
            EditorFrame();
            io.AddKeyEvent(ImGuiKey.ModAlt, true);
            io.AddMouseButtonEvent(0, true);
            EditorFrame();
            io.AddMousePosEvent(240, 240);
            EditorFrame();
            io.AddMouseButtonEvent(0, false);
            io.AddKeyEvent(ImGuiKey.ModAlt, false);
            EditorFrame();
            Require(selection.Count == 2 && selection.Primary == sibling && panel.Camera.Yaw == 0);
            for (int i = -32; i < 128; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                EditorFrame();
                if (i >= 0) Require(GC.GetAllocatedBytesForCurrentThread() == before);
            }
            Require(device.UploadCount == uploads);
            Console.WriteLine("GPU axis drag, marquee and selection overlay passed without mesh uploads.");
            device.WaitIdle();

            void EditorFrame()
            {
                Backend.ImGuiImplSDL3.SDLRenderer3NewFrame();
                ImGui.NewFrame();
                using (var window = Ui.Window("Mesh").FillViewport().Borderless().Draw())
                {
                    using var view = window.Viewport(panel).Selection(selection).Gizmo(selection.Primary).Draw();
                    Require(!view.Clicked());
                    view.Draw(assembly);
                }
                ImGui.Render();
                Backend.ImGuiImplSDL3.SDLRenderer3RenderDrawData(ImGui.GetDrawData(), renderer);
            }

            void SubmitInputFrame(bool smooth = false, bool physical = true)
            {
                Backend.ImGuiImplSDL3.SDLRenderer3NewFrame();
                ImGui.NewFrame();
                using (var window = Ui.Window("Mesh").FillViewport().Borderless().Draw())
                {
                    using var view = window.Viewport(panel).Supersample(smooth).Draw();
                    if (view.Clicked()) clicks++;
                    if (physical)
                    {
                        view.Light(Light.Point(new(1, 1, 2), Vector3.One, 2, 5));
                        view.Mesh(mesh).Material(Material.Metal(Vector3.One)).Draw();
                    }
                    else view.Mesh(mesh).Color(Vector4.UnitX).Draw();
                }
                ImGui.Render();
                Backend.ImGuiImplSDL3.SDLRenderer3RenderDrawData(ImGui.GetDrawData(), renderer);
            }
        }
        finally
        {
            Backend.ImGuiImplSDL3.SDLRenderer3Shutdown();
            ImGui.DestroyContext(context);
            SDL.DestroyTexture(output);
        }
    }

    private static void Pixel(SDLRendererPtr renderer, int center, bool red)
    {
        var rgb = Read(renderer, center);
        if (red ? rgb >> 16 <= (rgb >> 8 & 255) || rgb >> 16 <= (rgb & 255) : rgb != 0)
            throw new InvalidOperationException($"Unexpected center pixel {rgb:X6}.");
    }

    private static int Read(SDLRendererPtr renderer, int center)
    {
        var surface = SDL.RenderReadPixels(renderer, default);
        Require(!surface.IsNull);
        try
        {
            byte r, g, b, a;
            Require(SDL.ReadSurfacePixel(surface, center, center, &r, &g, &b, &a));
            return r << 16 | g << 8 | b;
        }
        finally { SDL.DestroySurface(surface); }
    }

    private static void Require(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new InvalidOperationException($"{test} failed. {SDL.GetErrorS()}");
    }
}
