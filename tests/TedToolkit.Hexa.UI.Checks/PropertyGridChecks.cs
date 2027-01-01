using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;

internal static class PropertyGridChecks
{
    private static readonly (Finish Value, string Text)[] Choices =
        [(Finish.Steel, "Steel"), (Finish.Brass, "Brass")];

    internal static unsafe void Run()
    {
        CheckTransactions();
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
            io.ConfigInputTrickleEventQueue = false;
            io.Fonts.AddFontDefault();
            CheckRows(io);
        }
        finally { ImGui.DestroyContext(context); }
    }

    private static void CheckTransactions()
    {
        var editor = new PartInspector(2);
        editor.Select(0);
        var initial = editor[0];
        editor.Draft = new PartProperties { Scale = 2, Finish = Finish.Paint, Position = Vector3.One };
        Require(editor.Dirty && editor[0] == initial, "edits stay in draft");
        editor.Cancel();
        Require(editor.Draft == initial && editor.Apply() is null, "cancel restores original");
        editor.Draft.Scale = 3;
        editor.Select(1);
        Require(!editor.Dirty && editor.Draft == initial, "switch abandons pending edits");
        editor.Draft.Position = Vector3.UnitY;
        var change = editor.Apply();
        Require(change == new PartChange(1, initial, editor.Draft) && editor.Apply() is null, "one undo record");
        editor.Select(0);
        editor.Undo();
        Require(editor[0] == initial && editor[1].Position == Vector3.UnitY, "commit and undo are keyed");
        editor.Select(1);
        editor.Draft.Visible = false;
        editor.Cancel();
        Require(editor.Draft == editor[1] && editor.CanUndo, "cancel preserves last commit");
        editor.Undo();
        Require(editor.Draft == initial && editor[1] == initial && !editor.CanUndo, "undo restores object and draft");
    }

    private static void CheckRows(ImGuiIOPtr io)
    {
        var value = new PartProperties { Scale = 1 };
        Vector2 check = default, slider = default, z = default;
        int key = 0;
        bool readOnly = false, changed = false, checkFocused = false, comboFocused = false;

        void Frame(int width = 640, bool open = true, bool focus = false, bool measure = false)
        {
            io.DisplaySize = new(width, 480);
            ImGui.NewFrame();
            try
            {
                if (focus) ImGui.SetNextWindowFocus();
                using var window = Ui.Window("Inspector").FillViewport().Borderless().Draw(ref open);
                var parent = ImGui.GetID("probe");
                var start = ImGui.GetCursorScreenPos();
                float end = start.X + window.Available.X;
                long before = GC.GetAllocatedBytesForCurrentThread();
                using (var grid = window.PropertyGrid("editor", key))
                {
                    using (grid.Group("Appearance"))
                    {
                        grid.Text("Owner", "Frame");
                        changed = grid.CheckBox("Visible", ref value.Visible, readOnly);
                        checkFocused = open && ImGui.IsItemFocused();
                        var min = ImGui.GetItemRectMin();
                        check = (min + ImGui.GetItemRectMax()) / 2;
                        grid.Select("Finish", ref value.Finish, Choices, readOnly);
                        comboFocused = open && ImGui.IsItemFocused();
                        if (open) Require(min.X == ImGui.GetItemRectMin().X, "aligned editors");
                    }
                    using (grid.Group("Transform"))
                    {
                        grid.Number("Scale", ref value.Scale, 0.1f, 4f, readOnly);
                        slider = Vector2.Lerp(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), 0.75f);
                        grid.Vector("Position", ref value.Position, readOnly);
                        z = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                        if (open)
                        {
                            Require(ImGui.GetItemRectMax().X <= end + 1, "vector fits panel");
                            if (width < 160) Require(ImGui.GetItemRectMin().X == start.X, "stacked axes");
                        }
                    }
                }
                if (measure) Require(before == GC.GetAllocatedBytesForCurrentThread(), "warmed grid allocation");
                Require(ImGui.GetID("probe") == parent, "restore native ID stack");
            }
            finally { ImGui.EndFrame(); }
        }

        void Click(Vector2 at, bool switchObject = false, bool drag = false)
        {
            io.AddMousePosEvent(at.X, at.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            if (switchObject) key++;
            if (drag)
            {
                io.AddMousePosEvent(at.X + 50, at.Y);
                Frame();
            }
            io.AddMouseButtonEvent(0, false);
            Frame();
        }

        void Press(ImGuiKey button)
        {
            io.AddKeyEvent(button, true);
            Frame();
            io.AddKeyEvent(button, false);
            Frame();
            Frame();
        }

        Frame();
        Frame();
        Click(check, switchObject: true);
        Require(!value.Visible && !changed, "press cannot migrate to a new object");
        Click(check);
        Require(value.Visible && changed, "checkbox edit");
        Click(slider);
        Require(value.Scale is > 2 and <= 4, "numeric edit in range");
        Click(z, drag: true);
        Require(value.Position is { X: 0, Y: 0, Z: > 0 }, "edit only Z");
        var saved = value;
        readOnly = true;
        Click(check);
        Click(slider, drag: true);
        Click(z, drag: true);
        Require(value == saved, "read-only rows");
        readOnly = false;
        Frame(open: false);
        Require(!changed && value == saved, "hidden grid");
        io.AddMousePosEvent(800, 800);
        Frame(focus: true);
        Frame();
        Press(ImGuiKey.Tab);
        Require(checkFocused, "Tab focuses the first editable row");
        Press(ImGuiKey.Space);
        Require(!value.Visible, "keyboard activation");
        Press(ImGuiKey.Tab);
        Require(comboFocused, "Tab moves to enum");
        Press(ImGuiKey.Space);
        Press(ImGuiKey.DownArrow);
        Press(ImGuiKey.Enter);
        Require(value.Finish == Finish.Brass, "keyboard combo selection");

        ImGui.NewFrame();
        try
        {
            using var window = Ui.Window("Validation").Draw();
            using var grid = window.PropertyGrid("values", 0);
            int rejected = 0;
            float bad = float.NaN;
            int outOfRange = 11;
            var missing = Finish.Paint;
            Vector3 invalid = new(float.PositiveInfinity);
            try { grid.Number("Bad", ref bad, 0, 1); } catch (ArgumentOutOfRangeException) { rejected++; }
            try { grid.Number("Range", ref value.Scale, 2, 1); } catch (ArgumentOutOfRangeException) { rejected++; }
            try { grid.Vector("Vector", ref invalid); } catch (ArgumentOutOfRangeException) { rejected++; }
            try { grid.Select<Finish>("Empty", ref value.Finish, []); } catch (ArgumentException) { rejected++; }
            try { grid.Number("Limits", ref outOfRange, 1, 10); } catch (ArgumentOutOfRangeException) { rejected++; }
            try { grid.Select("Missing", ref missing, Choices); } catch (ArgumentOutOfRangeException) { rejected++; }
            Require(rejected == 6, "invalid input rejected");
        }
        finally { ImGui.EndFrame(); }
        for (int i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            Frame(i % 2 == 0 ? 640 : 140, measure: i >= 0);
        Console.WriteLine($"Property edits, validation, keyboard, cancellation and undo passed. {AllocationCheck.Samples} warmed frames allocated 0 managed bytes.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
