using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;

internal static partial class AssemblyCost
{
    // Same managed harness, separate renderer assemblies. Every version sees
    // the same 32 frames before the next block starts. No per-frame reflection.
    internal static void Interleave(string option, string older, string baseline)
    {
        using var a = LoadBlocks(older, option);
        using var b = LoadBlocks(baseline, option);
        using var c = LoadBlocks(AppContext.BaseDirectory, option);
        IEnumerator<PoseBlock>[] runners = [a, b, c];
        string[] versions = ["older", "baseline", "candidate"];
        const int blocks = 48;
        var data = new PoseBlock[blocks, runners.Length];
        var timer = Stopwatch.StartNew();
        for (int block = -32; block < blocks; ++block)
        {
            // Rotate first place and reverse direction to cover six permutations.
            int n = block + blocks;
            for (int pass = 0; pass < runners.Length; ++pass)
            {
                int version = (n + ((n & 1) == 0 ? pass : -pass)) % runners.Length;
                var runner = runners[version];
                try
                {
                    if (!runner.MoveNext()) throw new InvalidOperationException("Incomplete comparison.");
                }
                catch (InvalidOperationException error)
                {
                    throw new InvalidOperationException($"{versions[version]} block {block} failed.", error);
                }
                if (block >= 0) data[block, version] = runner.Current;
            }
            if (block == -1 && timer.ElapsedMilliseconds < 1000) block -= 32;
        }
        for (int block = 0; block < blocks; ++block)
        for (int version = 0; version < runners.Length; ++version)
        {
            var (order, total, writes, resolve, replay) = data[block, version];
            if (order != data[block, 0].Order) throw new InvalidOperationException("Unmatched selection.");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{option[2..]},{block},{versions[version]},{(order == 0 ? "Ordered" : "Shuffled")}," +
                $"{total:F3},{writes:F3},{resolve:F3},{replay:F3},0"));
        }
    }

    private static IEnumerator<PoseBlock> LoadBlocks(string directory, string option)
    {
        var context = new AssemblyLoadContext(directory);
        var root = Path.GetFullPath(directory);
        context.LoadFromAssemblyPath(Path.Combine(root, "TedToolkit.Hexa.Rendering.dll"));
        context.LoadFromAssemblyPath(Path.Combine(root, "TedToolkit.Hexa.Rendering.SDL3.dll"));
        var harness = context.LoadFromAssemblyPath(typeof(AssemblyCost).Assembly.Location);
        var factory = harness.GetType(nameof(AssemblyCost), true)!.GetMethod(nameof(PoseBlocks),
            BindingFlags.Static | BindingFlags.NonPublic)!;
        return factory.CreateDelegate<Func<string, IEnumerator<PoseBlock>>>()(option);
    }
}
