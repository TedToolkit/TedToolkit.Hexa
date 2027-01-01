using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

internal sealed partial class CallbackChecks
{
    private const string SaveLabel = "Save changes###save";

    private int _cancels, _saves, _toggles, _volume;
    private bool _enabled;
    private string _name = "";

    [UiAction] private void Cancel() => _cancels++;
    [UiAction] private void Save() => _saves++;
    [UiAction] private void Toggle(bool value) { _enabled = value; _toggles++; }
    [UiAction] private void Volume(int value) => _volume = value;

    internal static void Run(ImGuiIOPtr io) => new CallbackChecks().Check(io);

    private void Check(ImGuiIOPtr io)
    {
        Require(ReferenceEquals(SaveAction, SaveAction) && ReferenceEquals(VolumeAction, VolumeAction),
            "generated delegates are cached");
        Require(!ReferenceEquals(SaveAction, new CallbackChecks().SaveAction), "each owner has its own cache");
        var evaluations = 0;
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
                using var window = ImGuiRaii.Window("Callback actions");
                var ui = Ui.Current;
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
                    row.Button("Cancel").Ghost().OnClick(CancelAction).Draw();
                    row.Button(SaveLabel).Disabled(Disabled()).Primary().OnClick(SaveAction).Draw();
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
        Require(_cancels == 1 && _saves == 0, "first Tab reaches Cancel");
        Key(ImGuiKey.Tab);
        Key(ImGuiKey.Space);
        Require(_cancels == 1 && _saves == 1, "second Tab reaches Save");
        Click(cancel);
        Require(_cancels == 2 && _saves == 1, "left action receives Cancel");
        Click(save);
        Require(_cancels == 2 && _saves == 2, "right action receives Save");
        Frame(narrow: true);
        Click(cancel, narrow: true);
        Require(_cancels == 3 && _saves == 2, "narrow row keeps Cancel first");
        Click(save, narrow: true);
        Require(_cancels == 3 && _saves == 3, "narrow row stacks Save second");

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame(narrow: (i & 1) != 0);
            if (i >= 0 && bytes != 0)
                throw new Exception($"Callback row allocated {bytes} managed bytes.");
        }
        Require(_cancels == 3 && _saves == 3, "no activation replay");
        Console.WriteLine($"Generated actions, Tab order, native clicks and narrow overflow passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        CheckMixed(io);
        CheckEditors(io);
        CheckLifetime(io);
        CheckDispatch(io);
        CheckDirectChange(io);
    }

    private void CheckMixed(ImGuiIOPtr io)
    {
        int calls = 0;
        string Caption(bool chinese)
        {
            calls++;
            return chinese ? "保存" : "Save";
        }

        long Frame(int n)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Mixed actions");
                var origin = ImGui.GetCursorScreenPos();
                var right = origin.X + ImGui.GetContentRegionAvail().X;
                var chinese = (n & 1) != 0;
                var show = (n & 2) == 0;
                var previous = calls;
                var before = GC.GetAllocatedBytesForCurrentThread();
                RowButton first, last;
                using (var grid = Ui.Current.Grid().Columns(1))
                {
                    using var row = grid.Row();
                    row.Text(chinese ? "设置" : "Settings");
                    row.Spacer();
                    first = row.Button(chinese ? "取消" : "Cancel");
                    first.OnClick(this, static owner => owner.Cancel()).Draw();
                    if (show)
                        row.CheckBox(chinese ? "自动保存" : "Auto-save").OnChange(ToggleAction).Draw(_enabled);
                    last = row.Button(Caption(chinese));
                    last.OnClick(SaveAction).Draw();
                }
                Require(calls == previous + 1, "read dynamic caption once");
                Require(first.Min.Y == origin.Y && first.Min.Y == last.Min.Y &&
                    first.Max.X < last.Min.X && last.Max.X == right,
                    "nested mixed group follows source order and reaches the right edge");
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }

        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame(i);
            Require(i < 0 || bytes == 0, "mixed actions allocated");
        }
        Console.WriteLine($"Mixed conditional callbacks with alternating languages, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private void CheckEditors(ImGuiIOPtr io)
    {
        Vector2 toggle = default, slider = default, input = default;
        long Frame(bool cancel = false)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Callback editors");
                var origin = ImGui.GetCursorScreenPos();
                var width = ImGui.GetContentRegionAvail().X;
                var line = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
                var title = ImGui.GetTextLineHeightWithSpacing();
                toggle = origin + new Vector2(ImGui.GetFrameHeight() / 2);
                slider = origin + new Vector2(width * .7f, line + title + ImGui.GetFrameHeight() / 2);
                input = slider + Vector2.UnitY * (line + title);
                var before = GC.GetAllocatedBytesForCurrentThread();
                var enabled = _enabled;
                using (var root = Ui.Current.Column())
                {
                    using (var child = root.Row())
                        child.CheckBox("Enabled").OnChange(ToggleAction).Draw(enabled);
                    root.Slider("Volume").Range(0, 100).Step(5).OnChange(VolumeAction).Draw(_volume);
                    root.TextInput("Name").OnChange(this, static (owner, value) => owner._name = value).Draw(_name);
                    root.Slider("Gain").Range(0f, 1f).Disabled().OnChange(static _ => Unexpected()).Draw(.5f);
                    root.Slider("Balance").Range(0d, 1d).OnChange(static _ => Unexpected()).Draw(.5d);
                    Require(enabled == _enabled, "child closure cannot dispatch");
                    if (cancel) root.Cancel();
                }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { ImGui.EndFrame(); }
        }
        void Click(Vector2 target)
        {
            io.AddMousePosEvent(target.X, target.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
        }
        Frame();
        Click(toggle);
        Require(_enabled && _toggles == 1, "nested toggle dispatched once");
        Click(slider);
        Require(_volume == 70, "typed stepped slider");
        Click(input);
        io.AddInputCharactersUTF8("中文");
        Frame();
        Require(_name == "中文", "UTF-8 callback");
        Frame(cancel: true);
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            var bytes = Frame();
            Require(i < 0 || bytes == 0, "editor callbacks allocated");
        }
        Console.WriteLine($"Nested checkbox, typed slider and text callbacks, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private void CheckDirectChange(ImGuiIOPtr io)
    {
        Vector2 Frame()
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = Ui.Window("Direct change").Draw();
                var before = ImGui.GetCursorScreenPos();
                window.CheckBox("Toggle").OnChange(ToggleAction).Draw(_enabled)
                    .Slider("Volume").Range(0, 100).OnChange(VolumeAction).Draw(_volume)
                    .TextInput("Name").OnChange(static _ => Unexpected()).Draw(_name);
                return before + new Vector2(ImGui.GetFrameHeight() / 2);
            }
            finally { ImGui.EndFrame(); }
        }

        var original = _enabled;
        var calls = _toggles;
        var point = Frame();
        io.AddMousePosEvent(point.X, point.Y);
        Frame();
        io.AddMouseButtonEvent(0, true);
        Frame();
        io.AddMouseButtonEvent(0, false);
        Frame();
        Frame();
        Require(_enabled != original && _toggles == calls + 1, "direct change receives edited data exactly once");
    }

    private static void CheckLifetime(ImGuiIOPtr io)
    {
        ImGui.NewFrame();
        try
        {
            ImGui.SetNextWindowSize(io.DisplaySize);
            using var window = ImGuiRaii.Window("Callback lifetime");
            var ui = Ui.Current;
            using var row = ui.Row();
            var first = row.Button("First");
            var configured = first.OnClick(UnexpectedAction);
            try { configured.OnClick(UnexpectedAction).Draw(); throw new Exception("duplicate handler"); }
            catch (InvalidOperationException) { }
            configured.Draw();
            try { first.Draw(); throw new Exception("duplicate submission"); }
            catch (InvalidOperationException) { }
            _ = first.Clicked();
            try { first.OnClick(UnexpectedAction).Draw(); throw new Exception("late registration"); }
            catch (InvalidOperationException) { }
            row.Button("Cancelled").OnClick(UnexpectedAction).Draw();
            row.Cancel();
        }
        finally { ImGui.EndFrame(); }
    }

    private void CheckDispatch(ImGuiIOPtr io)
    {
        Vector2 point = default;
        bool Frame(bool cancel = false, bool fail = false)
        {
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(io.DisplaySize);
                using var window = ImGuiRaii.Window("Dispatch order");
                var before = _saves;
                using var root = Ui.Current.Column();
                bool clicked;
                using (var row = root.Row())
                {
                    var button = row.Button("Save");
                    button.OnClick(fail ? FailAction : SaveAction).Draw();
                    clicked = button.Clicked();
                    point = (button.Min + button.Max) / 2;
                }
                Require(_saves == before, "a native result or closing a child cannot dispatch");
                if (cancel) root.Cancel();
                return clicked;
            }
            finally { ImGui.EndFrame(); }
        }

        void Press()
        {
            io.AddMousePosEvent(point.X, point.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
        }
        Frame();
        var initial = _saves;
        Press();
        Require(Frame(cancel: true) && _saves == initial, "cancellation discards a captured activation");
        Press();
        Require(Frame() && _saves == initial + 1, "root dispatches exactly once");
        Press();
        try { Frame(fail: true); throw new Exception("missing callback failure"); }
        catch (ApplicationException) { }
        Frame();
        Require(_saves == initial + 2, "a failed callback never replays");
    }

    [UiAction]
    private void Fail() { _saves++; throw new ApplicationException(); }

    [UiAction]
    private static void Unexpected() => throw new Exception("Unexpected activation");

    private static float Width(string caption) => MathF.Ceiling(ImGui.CalcTextSize(caption, true).X +
        2 * ImGui.GetStyle().FramePadding.X);

    private static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
