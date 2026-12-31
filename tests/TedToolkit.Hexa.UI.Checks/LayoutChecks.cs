using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

internal static class LayoutChecks
{
    private static readonly int[] TrackWeights = [1, 2, 1];
    private const int Gap = 4;
    private const int ColumnWidth = 80;
    private const int TwoColumns = ColumnWidth * 2 + Gap;

    private sealed class Card : Component
    {
        internal int Draws;
        internal Vector2 LastSize;

        public override Vector2 Measure(float availableWidth) => new(availableWidth, ImGui.GetFrameHeight() * 2);

        public override void Draw(Vector2 size)
        {
            Draws++;
            LastSize = size;
            var row = Ui.Current.Row().Draw();
            row.Text("Card");
            row.Spacer();
            var close = row.Button("X");
            row.Submit(size.X);
            Require(close.Max.X == ImGui.GetItemRectMax().X, "nested row respects cell width");
        }
    }

    internal static void Run(ImGuiIOPtr io)
    {
        var card = new Card();
        var first = Frame(card, TwoColumns);
        Require(card.Draws == 1 && card.LastSize.X == ColumnWidth, "first frame measure and single submit");
        Frame(card, TwoColumns - 1);
        Require(card.Draws == 2 && card.LastSize.X == TwoColumns - 1, "responsive resize");
        io.AddMousePosEvent(first.Center.X, first.Center.Y);
        Frame(card, TwoColumns);
        io.AddMouseButtonEvent(0, true);
        Frame(card, TwoColumns);
        io.AddMouseButtonEvent(0, false);
        Require(Frame(card, TwoColumns).Clicked, "top layer receives click");
        Require(!Frame(card, TwoColumns).Clicked, "no replay");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var sample = Frame(card, TwoColumns);
            if (i >= 0 && sample.Bytes != 0)
                throw new InvalidOperationException($"Layout frame {i} allocated {sample.Bytes} bytes.");
        }
        Console.WriteLine($"Grid, wrap, stack and nested views passed. {AllocationCheck.Samples} warmed frames allocated 0 managed bytes.");
    }

    private static (Vector2 Center, bool Clicked, long Bytes) Frame(Card card, int width)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
            using var window = ImGuiRaii.Window("Layouts");
            Require(window.Succeed, "visible layout window");
            var before = GC.GetAllocatedBytesForCurrentThread();
            var ui = Ui.Current;
            var grid = ui.Grid().MinWidth(ColumnWidth).Gap(Gap).Draw();
            grid.Add(1, card);
            var b = grid.Button("B");
            var wide = grid.Button("Wide", span: 2).Primary();
            var start = ImGui.GetCursorScreenPos();
            grid.Submit(width);
            Require(b.Max.X == start.X + width && wide.Max.X == b.Max.X, "right edges and span");
            Require(wide.Min.Y >= start.Y + card.LastSize.Y + Gap, "line height");
            Require((b.Min.Y == start.Y) == (width == TwoColumns), "wrap before overflow");

            var fixedGrid = ui.Grid().Weights(TrackWeights).Gap(Gap).Draw();
            var a = fixedGrid.Button("First");
            var middle = fixedGrid.Button("Middle");
            var end = fixedGrid.Button("Last");
            fixedGrid.Submit(4 * ColumnWidth + 2 * Gap);
            Require(middle.Max.X - middle.Min.X == 2 * (a.Max.X - a.Min.X), "weighted widths");
            Require(end.Min.X - middle.Max.X == Gap, "weighted gap");

            var flow = ui.Wrap().Gap(Gap).Draw();
            var x = flow.Button("Tag A");
            var y = flow.Button("Tag B");
            var z = flow.Button("Tag C");
            var tagWidth = MathF.Ceiling(ImGui.CalcTextSize("Tag A").X + 2 * ImGui.GetStyle().FramePadding.X);
            flow.Submit(tagWidth * 2 + Gap);
            Require(x.Min.Y == y.Min.Y && z.Min.X == x.Min.X && z.Min.Y == x.Max.Y + Gap, "exact wrap boundary");

            var stack = ui.Stack().Draw();
            var back = stack.Button("Background").CaptureResponse();
            var top = stack.Button("Top", anchor: Anchor.TopRight).Ghost();
            stack.Wrap().Anchor(Anchor.TopRight).Draw().Text("*"); // An entire text-only layer is transparent.
            var extent = stack.Submit();
            Require(stack.ClickedIndex == (top.Clicked ? 1 : null), "loop result matches handle");
            Require(top.Max == back.Max && extent == back.Max - back.Min, "stack extent and anchor");
            Require(!back.Clicked && !back.Response.Active, "no activation through front layer");
            Require(ImGui.GetCursorScreenPos().Y >= back.Max.Y, "stack advances cursor");
            return ((top.Min + top.Max) / 2, top.Clicked, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            ImGui.EndFrame();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
