using System.Numerics;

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
        using (var grid = ui.BeginGrid(2))
        {
            if (grid)
            {
                Toggle(grid.Cell(), "Network", ref _network);
                Toggle(grid.Cell(), "Audio", ref _audio);
            }
        }

        ImGui.SeparatorText("Row   /   Immediate changes");
        using (var row = ui.BeginRow())
        {
            row.CheckBox("Alerts").Draw(ref _alerts);
            row.Text(_alerts ? "Notifications on" : "Notifications off");
        }

        ImGui.SeparatorText("Wrap   /   Natural widths");
        using (var wrap = ui.BeginWrap())
        {
            for (var i = 0; i < Tags.Length; i++)
                if (wrap.Button(Tags[i]).Clicked())
                    _selected = i;
        }
        ui.Text(Tags[_selected]);

        ImGui.SeparatorText("Stack   /   Separate hit regions");
        DrawPin(ui);

        ImGui.SeparatorText("Deferred cells   /   Apply both edits together");
        var form = ui.GridColumns(2);
        var name = form.Cell().TextInput("Nickname").Placeholder("Device name").Bind(ref _nickname);
        var volume = form.Cell().Slider("Volume").Range(0, 100).Step(5).Disabled(!_audio).Bind(ref _volume);
        form.Draw(name, volume);

        var actions = ui.Row();
        actions.Cell().Text(_network ? "Connected" : "Offline");
        actions.Spacer();
        var reset = actions.Button("Reset settings");
        actions.Draw();
        if (reset.Clicked)
            ResetFunctions();
    }

    private static void Toggle(Ui ui, string title, ref bool value)
    {
        ui.Text(title);
        ui.CheckBox("Enabled").Draw(ref value);
    }

    private void DrawPin(Ui ui)
    {
        var height = ImGui.GetFrameHeight();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), height);
        var label = _pinned ? "Unpin###pin" : "Pin###pin";
        var pin = new Vector2(ImGui.CalcTextSize(label, true).X + 2 * ImGui.GetStyle().FramePadding.X, height);
        using var stack = ui.BeginStack([new(size), new(pin, Anchor.Right)]);
        stack.Cell();
        if (ImGui.Button("Open project", size))
            _notice.Show("Opened project", NoticeDuration);
        if (stack.Cell().Button(label).Clicked())
            _pinned = !_pinned;
    }
}
