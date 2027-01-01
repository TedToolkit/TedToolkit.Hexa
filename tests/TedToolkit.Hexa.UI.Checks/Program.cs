using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;
using TedToolkit.Hexa.UI.Styles;

var context = ImGui.CreateContext();
try
{
    ImGui.SetCurrentContext(context);
    var io = ImGui.GetIO();
    io.DisplaySize = new Vector2(1024, 768);
    io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
    io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
    io.ConfigInputTrickleEventQueue = false;
    unsafe
    {
        io.IniFilename = null;
    }

    var first = Frame();
    Require(first.RightAligned, "cold right edge");
    Require(Frame(width: 410, extra: true).RightAligned, "new sibling on resize");
    Require(Frame(width: 410, caption: "Save changes###save").RightAligned, "translated width");
    Require(Frame(width: 118, extra: true).Stacked, "narrow row");
    ImGui.GetStyle().FontScaleDpi = 1.25f;
    Require(Frame(width: 517, extra: true).RightAligned, "fractional font scale");
    ImGui.GetStyle().FontScaleDpi = 1;
    CheckScopesAndLayout();
    CheckHostStyle();

    var target = Frame();
    io.AddMousePosEvent(target.Center.X, target.Center.Y);
    Require(!Frame().Clicked, "hover does not activate");
    io.AddMouseButtonEvent(0, true);
    Require(!Frame().Clicked, "press does not activate");
    io.AddMouseButtonEvent(0, false);
    Require(Frame(caption: "Keep###save").Clicked, "release with stable ID");
    Require(!Frame().Clicked, "no repeated activation");

    io.AddMouseButtonEvent(0, true);
    Require(!Frame(disabled: true).Clicked, "disabled press");
    io.AddMouseButtonEvent(0, false);
    Require(!Frame(disabled: true).Clicked, "disabled release");

    io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
    io.AddKeyEvent(ImGuiKey.Tab, true);
    Frame();
    io.AddKeyEvent(ImGuiKey.Tab, false);
    Frame();
    Require(io.NavActive && io.NavVisible, "Tab enters keyboard navigation");
    io.AddKeyEvent(ImGuiKey.Space, true);
    Require(Frame().Clicked, "keyboard activation with pointer outside the window");
    io.AddKeyEvent(ImGuiKey.Space, false);
    Require(!Frame().Clicked, "keyboard release does not repeat activation");

    for (var i = 0; i < AllocationCheck.Warmup; i++)
        Frame();

    long bytes = 0;
    for (var i = 0; i < AllocationCheck.Samples; i++)
        bytes += Frame().Allocated;

    Console.WriteLine($"Layout, host styles and interaction passed. {AllocationCheck.Samples} warmed rows allocated {bytes} managed bytes.");
    Require(bytes == 0, "warmed row allocation budget");
    FluentChecks.Run(io);
    CheckGallery(styled: false);
    CheckGallery(styled: true);
    CheckGallery(styled: true, layouts: true);
    CheckGallery(styled: true, layouts: true, controls: true);
    CheckGallery(styled: true, layouts: true, functions: true);
    LayoutChecks.Run(io);
    WidgetChecks.Run(io);
    CompositionChecks.Run(io);
    ComponentChecks.Run(io);
    FunctionChecks.Run(io);
    ScopeChecks.Run(io);
    CallbackChecks.Run(io);
    WindowActionChecks.Run(io);
    BuilderChecks.Run();
    TooltipChecks.Run(io);
}
finally
{
    ImGui.DestroyContext(context);
}

CostChecks.Run();
TedToolkit.Hexa.UI.Benchmark.CostScenes.CheckStreams();
TextMeasurementChecks.Run();
ButtonEventChecks.Run();
WindowBuilderChecks.Run();
SplitChecks.Run();
TreeViewChecks.Run();
VariableRowChecks.Run();
PropertyGridChecks.Run();

static void CheckGallery(bool styled, bool layouts = false, bool controls = false, bool functions = false)
{
    var gallery = new Gallery(styled, layouts, controls, functions);
    for (var frame = -AllocationCheck.Warmup; frame < AllocationCheck.Samples; frame++)
    {
        ImGui.NewFrame();
        try
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            gallery.Draw();
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (frame >= 0 && bytes != 0)
                throw new InvalidOperationException($"Gallery styled={styled}, layouts={layouts}, controls={controls}, functions={functions}, frame {frame} allocated {bytes} bytes.");
        }
        finally
        {
            ImGui.EndFrame();
        }
    }
    Console.WriteLine($"Gallery styled={styled}, layouts={layouts}, controls={controls}, functions={functions} allocated 0 managed bytes in {AllocationCheck.Samples} warmed frames.");
}

static Sample Frame(int width = 600, bool extra = false, bool disabled = false,
    string caption = "Save###save")
{
    ImGui.NewFrame();
    try
    {
        ImGui.SetNextWindowPos(new Vector2(20, 20));
        ImGui.SetNextWindowSize(new Vector2(width, 320));
        using var window = ImGuiRaii.Window("Toolbar");
        Require(window.Succeed, "visible toolbar");
        var start = ImGui.GetCursorScreenPos();
        var end = start.X + ImGui.GetContentRegionAvail().X;
        var spacing = ImGui.GetStyle().ItemSpacing;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var ui = Ui.Current;
        var row = ui.Row();
        row.Text("Files");
        row.Spacer();
        var open = extra ? row.Button("Open") : default;
        var save = row.Button(caption).Disabled(disabled).Tooltip("Save the file");
        row.Submit();
        var clicked = save.Clicked();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Require(ImGui.GetStyle().ItemSpacing == spacing, "restore spacing");
        ImGui.TextUnformatted("Native item after row");
        Require(ImGui.GetItemRectMin().Y >= save.Max.Y, "advance parent cursor");
        Require(save.Clicked() == clicked, "snapshot after another item");
        return new Sample(save.Max.X == end, extra && save.Min.Y > start.Y && open.Min.Y == save.Min.Y &&
            open.Max.X + spacing.X == save.Min.X && save.Max.X == end,
            (save.Min + save.Max) / 2, clicked, allocated);
    }
    finally
    {
        ImGui.EndFrame();
    }
}

static void CheckHostStyle()
{
    ImGui.NewFrame();
    try
    {
        var ui = Ui.Current;
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize / 2);
        using var window = ImGuiRaii.Window("Host style");
        Require(window.Succeed, "host style window");
        var style = ImGui.GetStyle();
        var hostGap = style.ItemSpacing * 2;
        using var spacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing, hostGap);
        using var padding = ImGuiRaii.StyleVar(ImGuiStyleVar.FramePadding, style.FramePadding * 2);
        var hostFill = new Vector4(Vector3.UnitY, 1);
        using var color = ImGuiRaii.StyleColor(ImGuiCol.Button, hostFill);
        ImGui.Button("Save###native");
        var native = ImGui.GetItemRectSize();
        ui.Button("Save###immediate").Draw();
        var immediate = ImGui.GetItemRectSize();
        var row = ui.Row();
        var first = row.Button("Save###first");
        var second = row.Button("Save###second");
        row.Submit();
        Require(immediate == native && first.Max - first.Min == native, "host frame padding");
        Require(second.Min.X - first.Max.X == hostGap.X, "default row inherits host gap");
        Require(style.ItemSpacing == hostGap && style.Colors[(int)ImGuiCol.Button] == hostFill,
            "native style survives immediate and deferred controls");

        var drawList = ImGui.GetWindowDrawList();
        var start = drawList.VtxBuffer.Size;
        var mixed = ui.Row();
        mixed.Muted("Draft");
        mixed.Spacer();
        mixed.Button("Discard").Danger(color: Vector4.UnitW).Draw();
        mixed.Button("Keep").Primary().Draw();
        mixed.Submit();
        Require(HasColor(start, ImGui.GetColorU32(ImGuiCol.TextDisabled)), "muted caption drawn");
        Require(HasColor(start, ImGui.GetColorU32(Vector4.UnitW)), "custom danger fill drawn");
        Require(HasColor(start, ImGui.GetColorU32(ImGuiCol.ButtonActive)), "primary fill drawn");

        start = drawList.VtxBuffer.Size;
        ui.Button("Back").Ghost().Draw();
        Require(!HasColor(start, ImGui.GetColorU32(ImGuiCol.Button)), "no idle ghost fill");
        Require(style.Colors[(int)ImGuiCol.Button] == hostFill, "restore host after mixed styles");

        static bool HasColor(int from, uint expected)
        {
            var vertices = ImGui.GetWindowDrawList().VtxBuffer;
            for (var i = from; i < vertices.Size; i++)
                if (vertices[i].Col == expected)
                    return true;
            return false;
        }
    }
    finally
    {
        ImGui.EndFrame();
    }
}

static void CheckScopesAndLayout()
{
    ImGui.NewFrame();
    try
    {
        ImGui.SetNextWindowSize(new Vector2(280, 140));
        ImGui.SetNextWindowCollapsed(true);
        using (var collapsed = ImGuiRaii.Window("Collapsed"))
            Require(!collapsed, "collapsed window");

        ImGui.SetNextWindowSize(new Vector2(620, 400));
        using var window = ImGuiRaii.Window("Layout");
        Require(window.Succeed, "second window");
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        DiscardUnsubmittedRow();
        var empty = Ui.Current.Row();
        empty.Submit();
        var spaces = Ui.Current.Row();
        spaces.Spacer();
        spaces.Submit();
        Require(ImGui.GetCursorScreenPos() == start, "empty rows leave cursor unchanged");

        var ui = Ui.Current.Row().Gap(3);
        ui.Spacer();
        var middle = ui.Button("Middle");
        ui.Spacer(2);
        var last = ui.Button("Last");
        try
        {
            _ = middle.Min;
            throw new Exception("premature read accepted");
        }
        catch (InvalidOperationException) { }

        ui.Submit();
        try
        {
            middle = middle.Disabled();
            throw new Exception("late configuration accepted");
        }
        catch (InvalidOperationException) { }

        var left = middle.Min.X - start.X - 3;
        var right = last.Min.X - middle.Max.X - 6;
        Require(MathF.Abs(left * 2 - right) <= 1, "weighted spacers");
        Require(last.Max.X == start.X + width, "cumulative rounding");
        var spacing = ImGui.GetStyle().ItemSpacing;
        DrawChild();
        Require(ImGui.GetStyle().ItemSpacing == spacing, "early return from child");

        try
        {
            ui.Submit();
            throw new Exception("repeat draw accepted");
        }
        catch (InvalidOperationException) { }

        try
        {
            ui.Spacer();
            throw new Exception("late item accepted");
        }
        catch (InvalidOperationException) { }

        var large = Ui.Current.Row();
        var firstAction = large.Button("Before growth");
        for (var i = 0; i < 128; i++)
            large.Spacer();
        firstAction = firstAction.Disabled();
        large.Submit();
        Require(!firstAction.Clicked() && firstAction.Max.X > firstAction.Min.X, "row handle survives growth");
    }
    finally
    {
        ImGui.EndFrame();
    }
}

static void DiscardUnsubmittedRow()
{
    var row = Ui.Current.Row();
    row.Button("Discard");
}

static void DrawChild()
{
    using var child = ImGuiRaii.Child("nested", new Vector2(300, 100));
    if (!child)
        return;

    using var spacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(7));
    var row = Ui.Current.Row().Gap(4);
    row.Spacer();
    var action = row.Button("Child");
    row.Submit();
    if (!action.Clicked())
        return;

    throw new InvalidOperationException("Unexpected child activation.");
}

static void Require(bool condition, string check)
{
    if (!condition)
        throw new InvalidOperationException($"Failed check: {check}");
}

internal readonly record struct Sample(bool RightAligned, bool Stacked, Vector2 Center, bool Clicked, long Allocated);

internal static class AllocationCheck
{
    internal const int Warmup = 128;
    internal const int Samples = 1024;
}
