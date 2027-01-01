using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Benchmark;

internal static class CostChecks
{
    internal static void Run()
    {
        Run(captions: false);
        Run(captions: true);
    }

    private static unsafe void Run(bool captions)
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new(1024, 768);
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            if (captions) CostScenes.ConfigureCaptions(requireFont: false);
            var scenes = new CostScenes();
            foreach (var scene in Enum.GetValues<CostScenes.Scene>())
            {
                if (CostScenes.Captions.Contains(scene) != captions) continue;
                scenes.Verify(scene);
                for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
                {
                    var frame = i < 0 ? i + AllocationCheck.Warmup : i;
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    CostScenes.Begin();
                    scenes.Native(scene, frame);
                    ImGui.Render();
                    CostScenes.Begin();
                    scenes.Fluent(scene, frame);
                    ImGui.Render();
                    if (i >= 0 && GC.GetAllocatedBytesForCurrentThread() != before)
                        throw new InvalidOperationException($"{scene} allocated in pair {i}.");
                }
                Console.WriteLine($"{scene} geometry matched. {AllocationCheck.Samples} frame pairs allocated 0 managed bytes.");
            }
        }
        finally
        {
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
        }
    }
}
