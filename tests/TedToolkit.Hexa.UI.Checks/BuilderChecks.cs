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
        // No active frame. Building options must not enter ImGui or rent layout storage.
        var options = Ui.Window("Builder options").Size(800, 560).Resizable();
        var grid = Ui.Current.Grid().MinWidth(100).MaxColumns(2).HorizontalGap(ColumnGap).VerticalGap(RowGap);
        var button = Ui.Current.Button("Save").BusyText("Saving");
        var size = Unsafe.SizeOf<ButtonBuilder>();
        // Three managed references, one packed palette and four one-byte switches.
        var budget = 3 * IntPtr.Size + Unsafe.SizeOf<ButtonColors>() + 4 * sizeof(bool);
        Require(size <= budget, "button value grew past its payload budget");

        var open = true;
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var window = options.Draw(ref open))
                using (var child = window.Child().Border().HorizontalScroll().Draw())
                {
                    Require(child.Visible, "window and child entered");
                    var origin = ImGui.GetCursorScreenPos();
                    var unused = child.Row().Gap(ColumnGap);
                    var container = grid.Draw();
                    _ = container.Stack().Key(1);
                    var first = container.Button("First");
                    var second = container.Button("Second");
                    var third = container.Button("Third");
                    container.Submit(Width);
                    Require(first.Min == origin && first.Max.X + ColumnGap == second.Min.X, "builder construction has no layout effect");
                    Require(second.Max.X == origin.X + Width && third.Min.Y == first.Max.Y + RowGap,
                        "responsive cap and independent gaps");

                    CheckWeightedGrid(child.Content);
                    var centered = unused.Align(Alignment.Center).Draw();
                    var action = centered.Button("Centered");
                    centered.Submit(Width);
                    var margin = MathF.Floor((Width - (action.Max.X - action.Min.X)) / 2);
                    Require(action.Min.X == origin.X + margin, "centered fixed group");

                    using (var row = unused.Align(Alignment.End).Draw())
                    {
                        row.Button("Cancel").Ghost().Draw()
                            .Button("Done").Primary().Tooltip("Complete").Draw();
                    }
                    Require(ImGui.GetItemRectMax().X == origin.X + child.Available.X, "right-aligned group");
                    var style = ImGui.GetStyle();
                    var original = style.Colors[(int)ImGuiCol.Button];
                    button.Primary().Background(Vector4.One).Disabled().Draw();
                    button.Draw();
                    Require(style.Colors[(int)ImGuiCol.Button] == original, "per-item palette restoration");
                }
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "builder allocation");
            }
            finally { ImGui.EndFrame(); }
        }
        Console.WriteLine($"Builder scopes, responsive tracks, alignment and {size}-byte buttons, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void CheckWeightedGrid(Ui ui)
    {
        Span<int> weights = stackalloc int[] { 1, 2 };
        var grid = ui.Grid().Weights(weights).Gap(0).Draw();
        weights[0] = 2;
        var first = grid.Button("Small");
        var second = grid.Button("Large");
        grid.Submit(Width);
        Require(second.Max.X - second.Min.X == 2 * (first.Max.X - first.Min.X), "Draw consumed weights once");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
