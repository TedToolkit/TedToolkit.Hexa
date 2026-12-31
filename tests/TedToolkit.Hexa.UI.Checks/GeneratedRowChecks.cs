using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

internal static class GeneratedRowChecks
{
    private const string SaveLabel = "Save changes###save";

    internal static void Run(ImGuiIOPtr io)
    {
        int cancels = 0, saves = 0, evaluations = 0;
        Vector2 cancel = default, save = default;

        bool Disabled()
        {
            evaluations++;
            return false;
        }

        long Frame(bool focus = false, bool narrow = false)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                if (focus) ImGui.SetNextWindowFocus();
                using var window = ImGuiRaii.Window("Generated row actions");
                var ui = new Ui();
                var origin = ImGui.GetCursorScreenPos();
                var style = ImGui.GetStyle();
                var gap = style.ItemSpacing.X;
                var height = ImGui.GetFrameHeight();
                var right = origin.X + ImGui.GetContentRegionAvail().X;
                var cancelWidth = Width("Cancel");
                var saveWidth = Width(SaveLabel);
                if (narrow)
                    ImGui.SetCursorScreenPos(new(right - Math.Max(cancelWidth, saveWidth), origin.Y));

                var start = ImGui.GetCursorScreenPos();
                var previous = evaluations;
                var before = GC.GetAllocatedBytesForCurrentThread();
                using (var row = ui.Row())
                {
                    if (!narrow) row.Text("Settings");
                    row.Spacer();
                    if (row.Button("Cancel").Ghost().Clicked())
                        cancels++;
                    if (row.Button(SaveLabel).Disabled(Disabled()).Primary().Clicked())
                        saves++;
                }
                Require(evaluations == previous + 1, "modifier evaluated exactly once");
                Require(ImGui.GetItemRectMax().X == right, "last button reaches right edge");
                Require(ImGui.GetItemRectMax().Y == start.Y + height + (narrow ? height + style.ItemSpacing.Y : 0),
                    "native row height");
                cancel = new(right - cancelWidth / 2 - (narrow ? 0 : gap + saveWidth), start.Y + height / 2);
                save = new(right - saveWidth / 2, start.Y + height / 2 + (narrow ? height + style.ItemSpacing.Y : 0));
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }

        void Key(ImGuiKey key)
        {
            io.AddKeyEvent(key, true);
            Frame();
            io.AddKeyEvent(key, false);
            Frame();
        }

        void Click(Vector2 point, bool narrow = false)
        {
            io.AddMousePosEvent(point.X, point.Y);
            Frame(narrow: narrow);
            io.AddMouseButtonEvent(0, true);
            Frame(narrow: narrow);
            io.AddMouseButtonEvent(0, false);
            Frame(narrow: narrow);
        }

        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        Frame(focus: true);
        Frame();
        Key(ImGuiKey.Tab);
        Key(ImGuiKey.Space);
        Require(cancels == 1 && saves == 0, "first Tab reaches Cancel");
        Key(ImGuiKey.Tab);
        Key(ImGuiKey.Space);
        Require(cancels == 1 && saves == 1, "second Tab reaches Save");
        Click(cancel);
        Require(cancels == 2 && saves == 1, "left action receives Cancel");
        Click(save);
        Require(cancels == 2 && saves == 2, "right action receives Save");
        Frame(narrow: true);
        Click(cancel, narrow: true);
        Require(cancels == 3 && saves == 2, "narrow row keeps Cancel first");
        Click(save, narrow: true);
        Require(cancels == 3 && saves == 3, "narrow row stacks Save second");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame(narrow: (i & 1) != 0);
            if (i >= 0 && bytes != 0)
                throw new Exception($"Generated row allocated {bytes} managed bytes.");
        }
        Require(cancels == 3 && saves == 3, "no activation replay");
        CheckNested(io);
        CheckFallback(io);
        Console.WriteLine($"Roslyn rows, Tab order, native clicks and narrow overflow passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private static void CheckNested(ImGuiIOPtr io)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(io.DisplaySize);
            using var window = ImGuiRaii.Window("First generated grid");
            var origin = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            var gap = ImGui.GetStyle().ItemSpacing.X;
            var column = MathF.Round((width - gap - 2) / 2) + 1;
            var total = Width("Cancel") + Width("Apply") + Width("Save") + 2 * gap;
            var height = ImGui.GetFrameHeight();
            var ui = new Ui();
            using var grid = ui.GridColumns(2);
            using var row = grid.Row();
            row.Text("Settings");
            row.Spacer();
            if (row.Button("Cancel").Clicked()) throw new Exception();
            if (row.Button("Apply").Clicked()) throw new Exception();
            if (row.Button("Save").Clicked()) throw new Exception();
            Require(total < column && ImGui.GetItemRectMax().Y == origin.Y + height, "three nested buttons on first frame");
        }
        finally { ImGui.EndFrame(); }
    }

    private static void CheckFallback(ImGuiIOPtr io)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(io.DisplaySize);
            using var window = ImGuiRaii.Window("Dynamic captions");
            var origin = ImGui.GetCursorScreenPos();
            var right = origin.X + ImGui.GetContentRegionAvail().X;
            var checks = 0;
            string Caption()
            {
                checks++;
                return "Dynamic";
            }

            using var row = new Ui().Row();
            row.Spacer();
            if (row.Button("First").Clicked()) throw new Exception();
            if (row.Button("Second").Clicked()) throw new Exception();
            if (row.Button(Caption()).Clicked()) throw new Exception();
            Require(checks == 1, "dynamic captions evaluated once");
            Require(ImGui.GetItemRectMax() == new Vector2(right, origin.Y + ImGui.GetFrameHeight()),
                "mixed run retains runtime placement");
        }
        finally { ImGui.EndFrame(); }
    }

    private static float Width(string caption) => MathF.Ceiling(ImGui.CalcTextSize(caption, true).X +
        2 * ImGui.GetStyle().FramePadding.X);

    private static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
