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
        var ui = Ui.Current;
        ui.Separator("Composer");
        ui.Text(title);
        ui.TextArea("##message").Draw(ref _draft);
        using (var actions = ui.Row().Gap(gap))
        {
            var clear = actions.Button("Clear").Disabled(_draft.Length == 0);
            if (styled) clear.Ghost();
            if (clear.Clicked()) _draft = "";

            actions.Spacer();
            var send = actions.Button("Send").Disabled(string.IsNullOrWhiteSpace(_draft));
            if (styled) send.Primary();
            if (send.Clicked())
            {
                _last = _draft;
                _draft = "";
            }
            if (showExample && actions.Button("Example").Clicked())
                _draft = "Could we review the layout together?";
        }

        using var preview = ui.Child(ChildOptions.Default.Height(ui.LineHeight * PreviewLines));
        preview.WrappedText(_last ?? "No messages yet");
    }
}
