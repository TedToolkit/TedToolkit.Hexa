using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;
using TedToolkit.Hexa.UI.RichText;

internal sealed partial class WindowActionChecks
{
    private TaskCompletionSource _finish = NewCompletion();
    private CancellationToken _token;
    private int _starts;
    private int _resets;
    private int _wakes;

    private static TaskCompletionSource NewCompletion() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [UiAction] private void Reset() => _resets++;

    [UiAction]
    private Task SaveAsync(CancellationToken token)
    {
        _starts++;
        _token = token;
        return _finish.Task;
    }

    [UiAction] private static ValueTask RefreshAsync() => ValueTask.CompletedTask;
    [UiAction] private static async ValueTask StopAsync(CancellationToken token) =>
        await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
    [UiAction] private Task FailAsync() => throw new InvalidOperationException("before returning a task");

    internal static void Run(ImGuiIOPtr io)
    {
        var command = new AsyncAction(async () => await Task.CompletedTask);
        Require(command.Execute() && !command.IsRunning && command.Error is null, "async lambda selects Task");
        var page = new WindowActionChecks();
        page.CheckWindows(io);
        page.CheckActions(io);
    }

    private void Hidden(in WindowScope window)
    {
        Require(!window.Visible && !Ui.Current.Visible, "hidden window");
        var enabled = true;
        var volume = 12;
        var name = "original";
        using var child = window.Child().Draw();
        using var nested = child.Child().Draw();
        Require(!child.Visible && !nested.Visible, "inherited child visibility");
        nested.Icon("!");
        Require(!nested.IconButton(0, "?", "Help") && nested.RichText([]) is null, "hidden extensions");
        CheckHidden(nested);
        static void CheckHidden(Ui ui)
        {
            Require(!ui.Visible && !ui.ScrollToTop() && !ui.Selectable("Hidden"), "active content stays hidden");
            ui.CheckBox("Network").OnChange(static _ => throw new Exception()).Draw(false)
                .Slider("Volume").Range(0, 100).OnChange(static _ => throw new Exception()).Draw(12)
                .TextInput("Name").OnChange(static _ => throw new Exception()).Draw("test")
                .Select<int>("Choice", []).OnChange(static _ => throw new Exception()).Draw(0)
                .ColorPicker("Accent").OnChange(static _ => throw new Exception()).Draw(Vector4.One);
        }
        nested.Heading("Hidden").CheckBox("Network").Draw(ref enabled)
            .Slider("Volume").Range(0, 100).Draw(ref volume)
            .TextInput("Name").Draw(ref name).Button("Reset").OnClick(ResetAction).Draw();
        using (var grid = nested.Grid(2))
        {
            grid.Cell().Heading("Network").CheckBox("Enabled").Draw(ref enabled)
                .Slider("Volume").Range(0, 100).Draw(ref volume).TextInput("Name").Draw(ref name);
            using var wrap = grid.Wrap();
            using var stack = wrap.Stack();
            stack.Add(NeverDraw.Instance);
            stack.CheckBox("Toggle").OnChange(static _ => throw new Exception()).Draw(enabled);
        }
        using (var row = child.Row())
        {
            row.Text("Hidden").Spacer().Button("Reset").Ghost().OnClick(ResetAction).Draw()
                .Button("Save").Primary().BusyText("Saving").OnClick(SaveAction).Draw();
            Require(!row.Button("Another").Disabled().Clicked(), "no hidden activation");
        }
        using (var grid = child.Grid().Columns(1))
            grid.Submit(grid.CheckBox("Bound").Bind(ref enabled));
        foreach (var _ in child.VisibleRows(10, child.LineHeight)) throw new Exception("hidden clipper");
        Require(enabled && volume == 12 && name == "original" && _starts == 0 && _resets == 0, "hidden state unchanged");
    }

    private sealed class NeverDraw : LayoutComponent
    {
        internal static readonly NeverDraw Instance = new();
        public override void Compose(Layout content) => throw new Exception("hidden component");
    }

    private void CheckWindows(ImGuiIOPtr io)
    {
        var clipped = false;
        for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            ImGui.NewFrame();
            try
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                var open = false;
                using (var closed = Ui.Window("Closed").Draw(ref open))
                    Hidden(in closed);
                ImGui.SetNextWindowCollapsed(true, ImGuiCond.Always);
                using (var collapsed = Ui.Window("Collapsed").Size(400, 200).Resizable().Draw())
                    Hidden(in collapsed);
                open = true;
                using (var window = Ui.Window("Visible").FillViewport().Borderless().Draw(ref open))
                {
                    Require(window.Visible && open, "visible window after hidden siblings");
                    using (var child = window.Child().Height(window.LineHeight * 4).Border().Draw())
                    {
                        Require(child.Visible, "visible child");
                        using var grid = child.Grid(2);
                        var value = true;
                        grid.Cell().Heading("Settings").CheckBox("Wi-Fi").Draw(ref value);
                        grid.Cell().Button("OK").Draw().Text("Ready");
                    }
                    ImGui.SetCursorScreenPos(io.DisplaySize * 2);
                    using (var outside = window.Child().Size(100, 100).Draw())
                    {
                        if (!outside.Visible)
                        {
                            clipped = true;
                            Hidden(in outside);
                        }
                    }
                    window.Button("Sibling").Draw();
                    Require(ImGui.GetItemRectMax() != default, "parent restored after child");
                }
                Require(i < 0 || before == GC.GetAllocatedBytesForCurrentThread(), "window allocation");
            }
            finally { ImGui.EndFrame(); }
        }
        Require(clipped, "native clipped child");
        Console.WriteLine($"Window, collapsed, closed and clipped child trees, {AllocationCheck.Samples} frames allocated 0 managed bytes.");
    }

    private void CheckActions(ImGuiIOPtr io)
    {
        Require(ReferenceEquals(SaveAction, SaveAction) && !ReferenceEquals(SaveAction, new WindowActionChecks().SaveAction),
            "one generated command per owner");
        Require(RefreshAction.Execute() && !RefreshAction.IsRunning && RefreshAction.Error is null, "completed ValueTask");
        Require(FailAction.Execute() && !FailAction.IsRunning && FailAction.Error is InvalidOperationException, "synchronous failure");
        var ignored = new TaskCompletionSource();
        Task IgnoreCancellation(CancellationToken token) => ignored.Task;
        var cooperative = new AsyncAction(IgnoreCancellation);
        cooperative.Execute();
        cooperative.Cancel();
        ignored.SetResult();
        Wait(cooperative);
        Require(!cooperative.IsCanceled && cooperative.Error is null, "a completed save wins over a late cancellation request");

        var host = new UiActionHost(() => Interlocked.Increment(ref _wakes));
        using (host)
        {
            Vector2 save = default, other = default, cancel = default;
            var disabled = false;
            long Frame()
            {
                ImGui.NewFrame();
                try
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    using var window = Ui.Window("Async").FillViewport().Borderless().Draw();
                    window.Button("Save immediately").Disabled(disabled).BusyText("Working").OnClick(SaveAction).Draw();
                    other = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                    var row = window.Row();
                    row.Text("Actions").Spacer();
                    var stop = row.Button("Cancel").Disabled(!SaveAction.CanCancel);
                    stop.OnClick(SaveAction.CancelAction).Draw();
                    var submit = row.Button("Save").Primary().Disabled(disabled).BusyText("Working");
                    var busy = SaveAction.IsRunning;
                    submit.OnClick(SaveAction).OnRightClick(static () => throw new Exception("busy right click")).Draw();
                    row.Dispose();
                    save = (submit.Min + submit.Max) / 2;
                    cancel = (stop.Min + stop.Max) / 2;
                    Require(!busy || !submit.Clicked(), "pending row button disabled");
                    Require(submit.Max.X - submit.Min.X == MathF.Ceiling(ImGui.CalcTextSize(busy ? "Working" : "Save").X +
                        2 * ImGui.GetStyle().FramePadding.X), "busy label measured before submission");
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                }
                finally { ImGui.EndFrame(); }
            }

            void Click(Vector2 point)
            {
                io.AddMousePosEvent(point.X, point.Y);
                Frame();
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMouseButtonEvent(0, false);
                Frame();
            }

            Frame();
            Frame();
            disabled = true;
            Click(save);
            Click(other);
            Require(_starts == 0, "explicit disable survives idle action state");
            disabled = false;
            Click(save);
            Require(_starts == 1 && SaveAction.IsRunning && !SaveAction.Execute(), "single activation");
            for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            {
                var bytes = Frame();
                Require(i < 0 || bytes == 0, "pending frame allocation");
            }
            io.AddMousePosEvent(save.X, save.Y);
            Frame();
            io.AddMouseButtonEvent(1, true);
            Frame();
            io.AddMouseButtonEvent(1, false);
            Frame();
            Click(save);
            Click(other);
            Click(cancel);
            Require(_starts == 1 && _token.IsCancellationRequested && !SaveAction.CanCancel && SaveAction.IsRunning,
                "cancel keeps operation disabled until completion");
            _finish.SetCanceled(_token);
            Wait(SaveAction);
            Require(_wakes == 1 && SaveAction.IsCanceled && SaveAction.Error is null, "cancellation wakes host");

            _finish = NewCompletion();
            Frame();
            Click(other);
            Require(_starts == 2 && !SaveAction.IsCanceled && SaveAction.IsRunning, "immediate button retries");
            var failure = new IOException("save failed");
            _finish.SetException(failure);
            Wait(SaveAction);
            Require(_wakes == 2 && SaveAction.Error == failure && !SaveAction.IsCanceled, "fault observed");

            _finish = NewCompletion();
            Frame();
            Click(save);
            Require(_starts == 3 && SaveAction.Error is null, "retry clears failure");
            _finish.SetResult();
            Wait(SaveAction);
            Require(_wakes == 3 && SaveAction.Error is null && !SaveAction.IsCanceled, "completion wakes host");
            Require(StopAction.Execute() && StopAction.IsRunning, "cancellable ValueTask");
        }
        Wait(StopAction);
        Require(_wakes == 3 && StopAction.IsCanceled, "host shutdown cancels and disconnects wakeups");
        Console.WriteLine($"Async buttons, cancellation, failure, retry and shutdown passed. {AllocationCheck.Samples} pending frames allocated 0 managed bytes.");
    }

    private static void Wait(AsyncAction action) =>
        Require(action.Completion.Wait(TimeSpan.FromSeconds(5)) && !action.IsRunning, "asynchronous completion");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
