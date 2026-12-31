using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class Composer(bool styled)
{
    private const int PreviewLines = 4;
    private string _draft = "";
    private string? _last;

    internal void Reset()
    {
        _draft = "";
        _last = null;
    }

    internal void Draw(string title, int gap, bool showExample)
    {
        var ui = new Ui();
        ImGui.SeparatorText("Composer");
        ui.Text(title);
        ui.TextArea("##message").Draw(ref _draft);
        RowButton clear, example, send;
        using (var actions = ui.Row(gap))
        {
            clear = actions.Button("Clear").Disabled(_draft.Length == 0);
            actions.Spacer();
            example = showExample ? actions.Button("Example") : default;
            send = actions.Button("Send").Disabled(string.IsNullOrWhiteSpace(_draft));
            if (styled)
            {
                clear.Ghost();
                send.Primary();
            }
        }
        if (clear.Clicked())
            _draft = "";
        if (showExample && example.Clicked())
            _draft = "Could we review the layout together?";
        if (send.Clicked())
        {
            _last = _draft;
            _draft = "";
        }

        using (var preview = ImGuiRaii.Child("Last local message", new Vector2(0, ImGui.GetTextLineHeightWithSpacing() * PreviewLines)))
        {
            if (preview)
            {
                using var wrap = ImGuiRaii.TextWrapPos(0);
                ui.Text(_last ?? "No messages yet");
            }
        }
    }
}
