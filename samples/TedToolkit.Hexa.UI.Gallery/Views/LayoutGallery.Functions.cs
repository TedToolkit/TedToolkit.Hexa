using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed partial class LayoutGallery
{
    private bool _network = true;
    private bool _audio;
    private bool _alerts = true;
    private int _volume = 50;
    private string _nickname = "";

    private void ResetFunctions()
    {
        _network = _alerts = true;
        _audio = false;
        _volume = 50;
        _nickname = "";
    }

    private void DrawFunctions(Ui ui)
    {
        ImGui.SeparatorText("Grid   /   Draw a function in each cell");
        using (var grid = ui.GridColumns(2))
        {
            Toggle(grid.Cell(), "Network", ref _network);
            Toggle(grid.Cell(), "Audio", ref _audio);
        }

        ImGui.SeparatorText("Row   /   React on the same line");
        using (var row = ui.Row())
        {
            row.CheckBox("Alerts", ref _alerts);
            row.Spacer();
            row.Text(_alerts ? "Notifications on" : "Notifications off");
        }

        ImGui.SeparatorText("Wrap   /   Natural widths");
        using (var wrap = ui.Wrap())
        {
            for (var i = 0; i < Tags.Length; i++)
                if (wrap.Button(Tags[i]).Clicked())
                    _selected = i;
        }
        ui.Text(Tags[_selected]);

        ImGui.SeparatorText("Stack   /   Separate hit regions");
        DrawPin(ui);

        ImGui.SeparatorText("Editors   /   Update values in place");
        using (var form = ui.GridColumns(2))
        {
            form.TextInput("Nickname").Placeholder("Device name").Changed(ref _nickname);
            form.Slider("Volume").Range(0, 100).Step(5).Disabled(!_audio).Changed(ref _volume);
        }

        using var actions = ui.Row();
        actions.Text(_network ? "Connected" : "Offline");
        actions.Spacer();
        if (actions.Button("Clear name").Disabled(_nickname.Length == 0).Clicked())
            _nickname = "";
        if (actions.Button("Reset settings").Clicked())
            ResetFunctions();
    }

    private static void Toggle(Layout cell, string title, ref bool value)
    {
        cell.Text(title);
        cell.CheckBox("Enabled", ref value);
    }

    private void DrawPin(Ui ui)
    {
        using var stack = ui.Stack();
        var open = stack.Button("Open project", minWidth: ImGui.GetContentRegionAvail().X);
        var pin = stack.Button(_pinned ? "Unpin###pin" : "Pin###pin", anchor: Anchor.Right);
        if (open.Clicked())
            _notice.Show("Opened project", NoticeDuration);
        if (pin.Clicked())
            _pinned = !_pinned;
    }
}
