using System.Diagnostics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class VariableRowChecks
{
    internal static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.Fonts.AddFontDefault();
            io.DisplaySize = new(510, 320);
            Check(io);
        }
        finally { ImGui.DestroyContext(context); }
    }

    private static void Check(ImGuiIOPtr io)
    {
        var rows = new VariableRowIndex(36);
        int[] keys = Enumerable.Range(1, 10_000).ToArray();
        rows.SetItems(keys);
        try
        {
            rows.SetItems([1, 1]);
            throw new InvalidOperationException("Duplicate key accepted");
        }
        catch (ArgumentException) { Require(rows.Count == keys.Length, "snapshot retained"); }
        const string wrapped = "Inspection report. The outer rim is clear. 检查完成。 Now checking the clearance to the next face.";
        string tail = "Working";
        float scroll = 0, max = 0, position = 0;
        int last = 0, tracked = 0;
        long ticks = 0, bytes = 0;
        void Frame(float? request = null, bool measure = false, bool stop = false)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("History").FillViewport().Borderless().Draw();
                using var child = window.Child().Draw();
                scroll = ImGui.GetScrollY();
                max = ImGui.GetScrollMaxY();
                position = float.NaN;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                foreach (int i in child.VariableRows(rows, followEnd: true))
                {
                    last = keys[i];
                    if (last == tracked) position = ImGui.GetCursorScreenPos().Y;
                    child.WrappedText(last == 10_000 ? tail : last % 2 == 0 ? wrapped : "Done");
                    if (stop) break;
                }
                if (measure)
                {
                    ticks += Stopwatch.GetTimestamp() - start;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                Require(rows.SubmittedCount < 40, "bounded submission");
                if (request.HasValue) ImGui.SetScrollY(request.Value);
            }
            finally { ImGui.EndFrame(); }
        }
        void Settle() { for (int i = 0; i < 6; i++) Frame(); }
        Settle();
        Require(last == 10_000 && scroll == max && max > 100_000, "initial tail");
        float previous = max;
        tail = "Working\nStep two\nStep three";
        rows.Invalidate(10_000);
        Settle();
        Require(max > previous && scroll == max, "growing tail");
        Frame(request: max / 2);
        Settle();
        tracked = rows.AnchorKey!.Value;
        Frame();
        float y = position;
        Require(tracked > 4000 && tracked < 6000 && float.IsFinite(y), "scroll away");
        void Anchored()
        {
            Settle();
            Require(rows.AnchorKey == tracked && MathF.Abs(position - y) <= 1, "stable reading position");
        }
        tail = wrapped;
        rows.Invalidate(10_000);
        Anchored();
        keys = [-2, -1, 0, ..keys];
        rows.SetItems(keys);
        Anchored();
        rows.Invalidate(1, 210);
        Anchored();
        rows.Invalidate(tracked - 1, 300);
        Anchored();
        keys = keys[3..];
        rows.SetItems(keys);
        Anchored();
        io.DisplaySize = new(300, 320);
        Anchored();
        ImGui.GetStyle().FontScaleDpi = 1.5f;
        Anchored();
        keys = keys.Where(key => key != tracked).ToArray();
        rows.SetItems(keys);
        Settle();
        Require(rows.AnchorKey == tracked + 1, "removed anchor selects successor");
        keys = Enumerable.Range(1, 10_000).ToArray();
        rows.SetItems(keys);
        Frame(stop: true);
        rows.ScrollToEnd();
        Settle();
        Require(last == 10_000 && scroll == max, "jump to end");
        Measure("warm");
        Measure("changing tail", update: true);
        Measure("resizing", resize: true);
        // After repeated resets only the tail has been visited. A distant jump
        // must see the new layout's estimates, even in untouched tree entries.
        io.DisplaySize = new(480, 320);
        Settle();
        Frame(request: 36 * 2048);
        Settle();
        Require(rows.AnchorKey == 2049, "fresh estimates outside the resized tail");
        rows.Invalidate(2, 136);
        Settle();
        Require(rows.AnchorKey == 2049, "offscreen update after resize");
        rows.ScrollToEnd();
        Settle();
        io.AddMousePosEvent(100, 100);
        Frame();
        io.AddMouseWheelEvent(0, 1);
        Settle();
        Require(scroll < max, "wheel pauses following");
        rows.SetItems([]);
        Frame();
        Require(rows.SubmittedCount == 0 && rows.AnchorKey is null, "empty history");

        void Measure(string name, bool update = false, bool resize = false)
        {
            ticks = bytes = 0;
            const int frames = 1024;
            for (int i = -128; i < frames; i++)
            {
                if (resize) io.DisplaySize = new(300 + (i & 1), 320);
                if (update)
                {
                    tail = (i & 1) == 0 ? "Working" : wrapped;
                    rows.Invalidate(10_000);
                }
                Frame(measure: i >= 0);
            }
            Require(bytes == 0, "variable rows allocated");
            Require(scroll == max && last == 10_000, $"pinned during updates {scroll}/{max} last={last} anchor={rows.AnchorKey}");
            Console.WriteLine($"History ({name}): {rows.SubmittedCount} rows, {ticks * 1e6 / Stopwatch.Frequency / frames:F2} us/frame, {bytes} B managed");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Variable rows: " + message);
    }
}
