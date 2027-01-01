using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed partial class Composer(bool styled)
{
    private const int PreviewLines = 4;
    private string _draft = "";
    private string? _last;

    internal void Reset()
    {
        _draft = "";
        _last = null;
    }

    internal void Draw(Ui ui, string title, int gap, bool showExample)
    {
        ui.Separator("Composer");
        ui.Text(title);
        ui.TextArea("##message").Draw(ref _draft);
        using (var actions = ui.Row().Gap(gap))
        {
            actions.Button("Clear").Ghost(styled).Disabled(_draft.Length == 0).OnClick(ClearAction).Draw()
                .Spacer()
                .Button("Send").Primary(styled).Disabled(string.IsNullOrWhiteSpace(_draft)).OnClick(SendAction).Draw();
            if (showExample)
                actions.Button("Example").OnClick(ExampleAction).Draw();
        }

        using var preview = ui.Child().Height(ui.LineHeight * PreviewLines).Draw();
        preview.WrappedText(_last ?? "No messages yet");
    }

    [UiAction] private void Clear() => _draft = "";

    [UiAction] private void Send()
    {
        _last = _draft;
        Clear();
    }

    [UiAction] private void Example() => _draft = "Could we review the layout together?";
}
