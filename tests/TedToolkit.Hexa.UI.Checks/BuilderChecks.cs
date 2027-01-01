using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

internal static class BuilderChecks
{
    private const int Width = 480;
    private const int ColumnGap = 8;
    private const int RowGap = 12;

    internal static void Run()
    {
        // Detect a missing shortcut whenever a native control is added to Ui.
        const System.Reflection.BindingFlags api = System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
        var shortcuts = typeof(WindowScope).GetMethods(api).Select(m => m.ToString()).ToHashSet();
        foreach (var method in typeof(Ui).GetMethods(api))
            Require(shortcuts.Contains(method.ToString()), $"missing window/child shortcut for {method}");
        // No active frame. Building options must not enter ImGui or rent layout storage.
        var settings = Ui.Window("Builder options").Size(800, 560).Resizable();
        var button = Ui.Current.Button("Save").BusyText("Saving");
        var size = Unsafe.SizeOf<ButtonBuilder>();
        // Five managed references, one packed palette and four one-byte switches.
        var budget = 5 * IntPtr.Size + Unsafe.SizeOf<ButtonColors>() + 4 * sizeof(bool);
        Require(size <= budget, "button value grew past its payload budget");

        Require(Unsafe.SizeOf<RowButton>() <= Unsafe.SizeOf<Layout>() + sizeof(long), "row uses a slot, not a button copy");
        // These fluent chains must be pure configuration even without an active frame.
        button = button.Primary(false).Ghost(false).Secondary(false).Danger(false).Link(false).Outline(false);
        var primary = button.OnClick(static () => { });
        var both = primary.OnRightClick(static () => { }).Disabled();
        var reversed = button.OnRightClick(static () => { }).OnClick(static () => { });
        try { both = both.OnClick(static () => { }); throw new Exception("duplicate event"); }
        catch (InvalidOperationException) { }

        // Title reference and two 8-byte words of sizing and flags, or a child extent and key/flags.
        Require(Unsafe.SizeOf<WindowBuilder>() <= IntPtr.Size + 2 * sizeof(long), "window builder copy budget");
        Require(Unsafe.SizeOf<ChildBuilder>() <= 2 * sizeof(long), "child builder copy budget");
        Require(Unsafe.SizeOf<Layout>() <= IntPtr.Size + sizeof(long), "layout contains only the shared lease");
        Require(Unsafe.SizeOf<WindowScope>() <= 2 * sizeof(long), "native scope stays small");
        var open = true;
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var window = settings.Draw(ref open))
                using (var child = window.Child().Border().HorizontalScroll().Draw())
                {
                    Require(child.Visible, "window and child entered");
                    var nested = child.Child().Height(child.LineHeight).Draw();
                    var alias = nested;
                    nested.Dispose();
                    alias.Dispose();
                    Require(child.Visible && Ui.Current.Visible, "closing both copies restores the parent once");
                    var origin = ImGui.GetCursorScreenPos();
                    var container = child.Grid().MinWidth(100).MaxColumns(2).HorizontalGap(ColumnGap).VerticalGap(RowGap);
                    var first = container.Button("First");
                    var second = container.Button("Second");
                    var third = container.Button("Third");
                    container.Submit(Width);
                    Require(first.Min == origin && first.Max.X + ColumnGap == second.Min.X, "grid starts at current cursor");
                    Require(second.Max.X == origin.X + Width && third.Min.Y == first.Max.Y + RowGap,
                        "responsive cap and independent gaps");

                    CheckWeightedGrid(child);
                    CheckSliderCells(child);
                    var centered = child.Row(Alignment.Center).Gap(ColumnGap);
                    var action = centered.Button("Centered");
                    centered.Submit(Width);
                    var margin = MathF.Floor((Width - (action.Max.X - action.Min.X)) / 2);
                    Require(action.Min.X == origin.X + margin, "centered fixed group");

                    using (var row = child.Row(Alignment.End).Gap(ColumnGap))
                    {
                        row.Button("Cancel").Ghost().Draw()
                            .Button("Done").Primary().Tooltip("Complete").Draw();
                    }
                    Require(ImGui.GetItemRectMax().X == origin.X + child.Available.X, "right-aligned group");
                    var style = ImGui.GetStyle();
                    var original = style.Colors[(int)ImGuiCol.Button];
                    button.Primary().Background(Vector4.One).Disabled().Draw();
                    button.Draw();
                    both.Draw();
                    reversed.Draw();
                    Require(style.Colors[(int)ImGuiCol.Button] == original, "per-item palette restoration");
                }
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "builder allocation");
            }
            finally { ImGui.EndFrame(); }
        }
        Console.WriteLine($"Builder scopes, responsive tracks, alignment and {size}-byte buttons, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void CheckSliderCells(Ui ui)
    {
        var roughness = 0.25f;
        var fill = 4f;
        using var grid = ui.Grid(2);
        grid.Cell().Slider("Roughness").Range(0f, 1f).Draw(ref roughness);
        var first = ImGui.GetItemRectMin().Y;
        grid.Cell().Slider("Fill").Range(0f, 20f).Draw(ref fill);
        Require(first == ImGui.GetItemRectMin().Y, "both model sliders share a grid row");
    }

    private static void CheckWeightedGrid(Ui ui)
    {
        Span<int> weights = stackalloc int[] { 1, 2 };
        var grid = ui.Grid().Weights(weights).Gap(0);
        weights[0] = 2;
        var first = grid.Button("Small");
        var second = grid.Button("Large");
        grid.Submit(Width);
        Require(second.Max.X - second.Min.X == 2 * (first.Max.X - first.Min.X), "Weights consumed the span once");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
