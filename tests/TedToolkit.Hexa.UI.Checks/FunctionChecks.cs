using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;

internal static class FunctionChecks
{
    private enum Scene { Grid, Row, Wrap, Stack, Dynamic, Nested, MeasuredRow, Editors, RowInput }
    private const int LargeCount = 257;
    private const int Width = 480;
    private const int CellWidth = 128;
    private static readonly bool[] Flags = new bool[LargeCount];

    private sealed class Observer : LayoutComponent
    {
        internal bool First, Second, Observed;
        internal int Notifications;

        public override void Compose(Layout content) => content.Text("Observer");

        public override void OnDrawn(Layout content)
        {
            Observed = First;
            Notifications++;
        }
    }

    internal static void Run(ImGuiIOPtr io)
    {
        foreach (var scene in Enum.GetValues<Scene>())
            Check(io, scene);
        CheckGuards(io);
        Console.WriteLine($"Immediate cells, dynamic loops, stack routing and deferred ref edits passed. Each of 9 paths allocated 0 managed bytes in {AllocationCheck.Samples} warmed frames.");
    }

    private static void Check(ImGuiIOPtr io, Scene scene)
    {
        var model = new Observer();
        var name = "";
        var volume = 0;
        var gain = .5f;
        var balance = .25;
        Vector2 target = default, input = default;
        int count = LargeCount;
        Array.Clear(Flags);
        io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);
        long Frame()
        {
            ImGui.NewFrame();
            try
            {
                using var window = Open(io);
                Require(window.Succeed, "function test window");
                var ui = Ui.Current;
                var origin = ImGui.GetCursorScreenPos();
                var height = ImGui.GetFrameHeight();
                target = origin + new Vector2(height / 2);
                var id = ImGui.GetID("Outside");
                var width = ImGui.CalcItemWidth();
                var before = GC.GetAllocatedBytesForCurrentThread();
                switch (scene)
                {
                    case Scene.Grid:
                    {
                        using var grid = ui.Native.Grid().Columns(2).Draw();
                        Require(grid.Succeed, "grid visible");
                        target = Toggle(grid.Cell(), ref model.First);
                        var next = Toggle(grid.Cell(), ref model.Second);
                        Require(next.X > target.X && next.Y == target.Y, "grid alignment");
                        break;
                    }
                    case Scene.Row:
                    {
                        using var row = ui.Native.Row().Draw();
                        target = Toggle(row.Cell(), ref model.First);
                        var next = Toggle(row.Cell(), ref model.Second);
                        Require(next.X > target.X && next.Y == target.Y, "row origins");
                        break;
                    }
                    case Scene.Wrap:
                    {
                        const float gap = 4;
                        var cell = MathF.Floor((ImGui.GetContentRegionAvail().X - gap) / 2);
                        using var wrap = ui.Native.Wrap().CellWidth(cell).Gap(gap).Draw();
                        target = Toggle(wrap.Cell(), ref model.First);
                        var second = Toggle(wrap.Cell(), ref model.Second);
                        var last = Toggle(wrap.Cell(), ref Flags[0]);
                        Require(second.Y == target.Y && last.X == target.X && last.Y > target.Y, "function wrap boundary");
                        break;
                    }
                    case Scene.Stack:
                    {
                        var size = new Vector2(CellWidth, height);
                        using var stack = ui.Native.Stack().Layers([new(new Vector2(Width, height)), new(size, Anchor.TopRight), new(size, Anchor.TopRight, false)]).Draw();
                        stack.Cell();
                        if (ImGui.Button("Underneath", new Vector2(Width, height))) model.Second = true;
                        Require(!ImGui.IsItemActive(), "lower layer activation");
                        target = Toggle(stack.Cell(), ref model.First);
                        stack.Cell().Text("*");
                        break;
                    }
                    case Scene.Dynamic:
                    {
                        using var grid = ui.Native.Grid().Columns(3).Draw();
                        if (!grid) throw new Exception("hidden table");
                        var changed = 0;
                        for (int i = 0; i < count; i++)
                        {
                            if (grid.CheckBox("Enabled").Changed(ref Flags[i])) changed++;
                            if (i == 0) target = Center();
                        }
                        Require(changed <= 1, "only one toggle");
                        model.First = Flags[0];
                        model.Second = Flags.AsSpan(1).Contains(true);
                        break;
                    }
                    case Scene.Nested:
                    {
                        var grid = ui.Grid().Columns(2).Draw();
                        var first = Setting(grid.Cell().Wrap().Draw().Cell(), ref model.First);
                        var second = Setting(grid.Cell().Stack().Draw().Cell(), ref model.Second);
                        grid.Add(model);
                        var previous = model.Notifications;
                        grid.Submit(first, second, width: Width);
                        Require(model.Notifications == previous + 1 && model.Observed == model.First, "write before notification");
                        break;
                    }
                    case Scene.MeasuredRow:
                    {
                        var row = ui.Row().Draw();
                        var first = Setting(row.Cell(), ref model.First);
                        row.Spacer();
                        var second = row.CheckBox("Other").Disabled().Bind(ref model.Second);
                        row.Submit(first, second, width: Width);
                        break;
                    }
                    case Scene.RowInput:
                    {
                        var row = ui.Row().Draw();
                        var edit = row.Bind(ui.TextInput("##nickname"), ref name);
                        row.Spacer();
                        row.Button("Save");
                        row.Submit(edit, width: Width);
                        break;
                    }
                    case Scene.Editors:
                    {
                        var form = ui.Column().Draw();
                        var label = ImGui.GetTextLineHeightWithSpacing();
                        target = origin + new Vector2(Width * .7f, label + height / 2);
                        input = target + Vector2.UnitY * (height + label + ImGui.GetStyle().ItemSpacing.Y);
                        var v = form.Slider("Volume").Range(0, 100).Step(5).Bind(ref volume);
                        var text = form.TextInput("Name").Placeholder("Type a name").Bind(ref name);
                        var g = form.Slider("Gain").Range(0f, 1f).Bind(ref gain);
                        var b = form.Slider("Balance").Range(0d, 1d).Bind(ref balance);
                        form.Submit(Edits.Combine(v, text), Edits.Combine(g, b), width: Width);
                        break;
                    }
                }
                Require(id == ImGui.GetID("Outside") && width == ImGui.CalcItemWidth(), "scopes restore ID and width");
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }
        void Click(Vector2 center)
        {
            io.AddMousePosEvent(center.X, center.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            Require(!model.First && !model.Second, "no premature toggle");
            io.AddMouseButtonEvent(0, false);
            Frame();
        }

        Frame();
        Click(target);
        if (scene is Scene.Editors or Scene.RowInput)
        {
            if (scene == Scene.Editors)
            {
                Require(volume == 70, "bound slider");
                Click(input);
            }
            io.AddInputCharactersUTF8("中文");
            Frame();
            Require(name == "中文", "bound text");
        }
        else if (!model.First || model.Second) throw new Exception($"Wrong toggle for {scene}.");
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            count = i % 2 == 0 ? LargeCount : 2;
            var bytes = Frame();
            if (i >= 0 && bytes > 0)
                throw new Exception($"{scene} allocated {bytes} bytes in frame {i}.");
            Require(scene is Scene.Editors or Scene.RowInput || model.First && !model.Second, "no repeated toggle");
        }
    }

    private static Vector2 Toggle(Ui ui, ref bool value)
    {
        ui.CheckBox("Enabled").Draw(ref value);
        return Center();
    }

    private static LayoutEdit<bool> Setting(Layout content, ref bool value) => content.CheckBox("Enabled").Bind(ref value);
    private static Vector2 Center() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;

    private static ImGuiRaii.WindowDisposable0 Open(ImGuiIOPtr io)
    {
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(io.DisplaySize);
        return ImGuiRaii.Window("Functions");
    }

    private static void CheckGuards(ImGuiIOPtr io)
    {
        ImGui.NewFrame();
        try
        {
            using var window = Open(io);
            Require(window.Succeed, "visible guard window");
            var ui = Ui.Current;
            var top = ImGui.GetID("Top");
            try
            {
                using var grid = ui.Native.Grid().Columns(2).Draw();
                using var row = grid.Cell().Native.Row().Draw();
                using var wrap = row.Cell().Native.Wrap().Draw();
                wrap.Cell(CellWidth).Text("Nested");
                throw new OperationCanceledException();
            }
            catch (OperationCanceledException) { }
            Require(top == ImGui.GetID("Top"), "exception unwinds nested cells");
            using (var grid = ui.Native.Grid().Columns(2).Draw())
            {
                var level = 1;
                var label = "";
                grid.Slider("Level").Range(0, 5).Draw(ref level);
                grid.TextInput("Label").Draw(ref label);
            }
            using (var wrap = ui.Native.Wrap().Draw())
            {
                try { wrap.Cell(); throw new Exception("Unknown wrap width accepted."); }
                catch (InvalidOperationException) { }
                wrap.Text("Auto");
            }
            var a = false;
            var b = false;
            var form = ui.Grid().Columns(2).Draw();
            var one = Setting(form.Cell(), ref a);
            var two = Setting(form.Cell(), ref b);
            var origin = ImGui.GetCursorScreenPos();
            try { form.Submit(); throw new Exception("missing edits accepted"); }
            catch (InvalidOperationException) { }
            try { form.Submit(one, one); throw new Exception("duplicate accepted"); }
            catch (InvalidOperationException) { }
            try { ui.Wrap().Draw().Submit(two); throw new Exception("foreign binding accepted"); }
            catch (InvalidOperationException) { }
            Require(ImGui.GetCursorScreenPos() == origin, "invalid bindings did not submit");
            form.Submit(one, two);
            try { form.Submit(one, two); throw new Exception("repeated draw accepted"); }
            catch (InvalidOperationException) { }
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
