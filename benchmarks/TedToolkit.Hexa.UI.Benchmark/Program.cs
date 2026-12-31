using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

Console.WriteLine($"ButtonBuilder size: {Unsafe.SizeOf<ButtonBuilder>()} bytes, RowButton: {Unsafe.SizeOf<RowButton>()} bytes");
Console.WriteLine($"WindowBuilder: {Unsafe.SizeOf<WindowBuilder>()} bytes, ChildBuilder: {Unsafe.SizeOf<ChildBuilder>()} bytes");
Console.WriteLine($"Layout handle: {Unsafe.SizeOf<Layout>()} bytes, window owner: {Unsafe.SizeOf<WindowScope>()} bytes");
if (args is ["--dynamic" or "--row-stages" or "--cost" or "--events" or "--layout" or "--windows"] or ["--dynamic" or "--row-stages" or "--cost" or "--events" or "--layout" or "--windows", _])
{
    CostRunner.Run(args);
    return;
}
if (args is ["--profile"])
{
    var benchmarks = new ButtonBenchmarks();
    benchmarks.Setup();
    try { benchmarks.Profile(); }
    finally { benchmarks.Cleanup(); }
    return;
}
if (args.Length == 0) args = ["--filter", "*", "--job", "short", "--inProcess"];
BenchmarkSwitcher.FromAssembly(typeof(ButtonBenchmarks).Assembly).Run(args);

/// <summary>Compare fluent value construction and row slot updates with the same configuration.</summary>
[MemoryDiagnoser]
public partial class ButtonBenchmarks
{
    // Fits inside the fixed viewport without scrolling.
    private const int RowsPerFrame = 16;
    private static readonly ButtonColors Colors = new(0xff885522, 0xffaa7733, 0xff442211, 0xffffffff);
    private ImGuiContextPtr _context;
    private bool _disabled;

    /// <summary>Set up a single offscreen context outside the measured iterations.</summary>
    [GlobalSetup]
    public unsafe void Setup()
    {
        _context = ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new(1024, 768);
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        _disabled = false;
        LayoutStorage.Reserve(RowsPerFrame, 1);
    }

    /// <summary>Measure the chain including the final value returned to the caller.</summary>
    [Benchmark]
    public ButtonBuilder Configure() => Ui.Current.Button("Save")
        .Colors(Colors).Tooltip("Save settings").BusyText("Working").Disabled(_disabled);

    /// <summary>Include both cached handlers in the returned value.</summary>
    [Benchmark]
    public ButtonBuilder ConfigureEvents() => Configure().OnClick(static () => { }).OnRightClick(static () => { });

    /// <summary>Measure a reusable value without entering a native window.</summary>
    [Benchmark]
    public WindowBuilder ConfigureWindow() => Ui.Window("Preferences").Size(800, 560).Resizable(!_disabled);

    /// <summary>Measure configuration without allocating a native child ID.</summary>
    [Benchmark]
    public ChildBuilder ConfigureChild() => Ui.Current.Child().Height(180).Border().HorizontalScroll().Key(0);

    /// <summary>Measure just the frame and window shared by the row cases.</summary>
    [Benchmark]
    public void EmptyWindow() => Frame(0);

    /// <summary>Include native frame and window setup in the end-to-end measurement.</summary>
    [Benchmark]
    public void Row() => Frame(1);

    /// <summary>Amortize a single host frame over several independent visible rows.</summary>
    [Benchmark(OperationsPerInvoke = RowsPerFrame)]
    public void Rows() => Frame(RowsPerFrame);

    private void Frame(int count)
    {
        ImGui.NewFrame();
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
        using (ImGuiRaii.Window("Benchmark"))
        {
            for (var i = 0; i < count; i++)
            {
                using var row = Ui.Current.Row();
                AddButton(row);
            }
        }
        ImGui.EndFrame();
    }

    private void AddButton(Layout row) =>
        row.Button("Save").Colors(Colors).Tooltip("Save settings").BusyText("Working").Disabled(_disabled);

    /// <summary>Exercise nested scope construction, ref writes and automatic submission.</summary>
    [Benchmark]
    public void Nested()
    {
        ImGui.NewFrame();
        using (var window = Ui.Window("Preferences").FillViewport().Borderless().Draw())
        using (var child = window.Child().Border().Draw())
        {
            using (var grid = child.Grid().Columns(2))
            {
                grid.Cell().Text("Network").CheckBox("Enabled").Draw(ref _disabled);
                grid.Cell().Text("Status").Button("Refresh").Draw();
            }
            using var row = child.Row(Alignment.End);
            row.Button("Reset").Draw().Button("Save").Colors(in Colors).Draw();
        }
        ImGui.EndFrame();
    }

    /// <summary>Release native resources after all iterations.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        LayoutStorage.Release();
        ImGui.DestroyContext(_context);
    }
}
