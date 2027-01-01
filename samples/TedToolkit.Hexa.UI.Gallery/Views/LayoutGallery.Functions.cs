namespace TedToolkit.Hexa.UI.Gallery;

internal sealed partial class LayoutGallery
{
    private bool _network = true;
    private bool _audio;
    private bool _alerts = true;
    private int _volume = 50;
    private string _nickname = "";

    [UiAction]
    private void ResetFunctions()
    {
        _network = _alerts = true;
        _audio = false;
        _volume = 50;
        _nickname = "";
    }

    [UiAction]
    private void ExplainReset() => _notice.Show("Reset restores network, audio, alerts, volume and name.", NoticeDuration);

    [UiAction]
    private void Rename(string value) => _nickname = value;

    [UiAction]
    private void SetVolume(int value) => _volume = value;

    private void DrawFunctions(Ui ui)
    {
        ui.Separator("Grid   /   Draw a function in each cell");
        using (var grid = ui.Grid(2))
        {
            Toggle(grid.Cell(), "Network", ref _network);
            Toggle(grid.Cell(), "Audio", ref _audio);
        }

        ui.Separator("Row   /   React on the same line");
        using (var row = ui.Row())
        {
            row.CheckBox("Alerts").Draw(ref _alerts)
                .Spacer().Text(_alerts ? "Notifications on" : "Notifications off");
        }

        ui.Separator("Wrap   /   Natural widths");
        using (var wrap = ui.Wrap())
        {
            for (var i = 0; i < Tags.Length; i++)
                if (wrap.Button(Tags[i]).Clicked())
                    _selected = i;
        }
        ui.Text(Tags[_selected]);

        ui.Separator("Stack   /   Separate hit regions");
        DrawPin(ui);

        ui.Separator("Editors   /   Apply changes when the form closes");
        using (var form = ui.Grid(2))
        {
            form.TextInput("Nickname").Placeholder("Device name").OnChange(RenameAction).Draw(_nickname)
                .Slider("Volume").Range(0, 100).Step(5).Disabled(!_audio).OnChange(SetVolumeAction).Draw(_volume);
        }

        using var actions = ui.Row();
        actions.Text(_network ? "Connected" : "Offline");
        actions.Spacer();
        if (_nickname.Length > 0)
            actions.Button("Clear name").OnClick(this, static page => page.Rename("")).Draw();
        actions.Button("Reset settings").Tooltip("Right-click to see what resets")
            .OnClick(ResetFunctionsAction).OnRightClick(ExplainResetAction).Draw();
    }

    private static void Toggle(Layout cell, string title, ref bool value)
    {
        cell.Text(title).CheckBox("Enabled").Draw(ref value);
    }

    private void DrawPin(Ui ui)
    {
        using var stack = ui.Stack();
        var open = stack.Button("Open project", minWidth: ui.Available.X);
        var pin = stack.Button(_pinned ? "Unpin###pin" : "Pin###pin", anchor: Anchor.Right);
        if (open.Clicked())
            _notice.Show("Opened project", NoticeDuration);
        if (pin.Clicked())
            _pinned = !_pinned;
    }
}
