using ktsu.ImGui.Markdown;
using ktsu.ImGui.SyntaxHighlighting;

namespace TedToolkit.Hexa.UI.Markdown;

/// <summary>Retains a single parsed document across frames and replaces it when the source changes.</summary>
public sealed class MarkdownView
{
    private readonly MarkdownConfig _config;
    private string? _source;
    private MarkdownDocument? _document;

    /// <summary>Creates a view with syntax highlighting or a host-supplied configuration.</summary>
    public MarkdownView(MarkdownConfig? config = null)
    {
        _config = config ?? new MarkdownConfig
        {
            CodeBlockRenderer = static (language, code) => ImGuiSyntaxHighlighting.Render(code, language ?? "text"),
            OnLinkClicked = static _ => { },
        };
    }

    /// <summary>Submits the current Markdown. Keep the original string for unchanged frames.</summary>
    public void Draw(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (_source != source)
        {
            _document = source.Length == 0 ? null : new MarkdownDocument(source);
            _source = source;
        }
        _document?.Render(_config);
    }
}
