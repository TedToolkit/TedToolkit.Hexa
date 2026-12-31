using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Gallery;
using TedToolkit.Hexa.UI.Markdown;
using TedToolkit.Hexa.UI.SDL3;

const int WindowWidth = 980;
const int NarrowWidth = 480;
const int NarrowHeight = 760;
const int WindowHeight = 640;
var narrow = args.Contains("--narrow");
var styled = args.Contains("--styled");
var controls = args.Contains("--controls");
var layouts = controls || args.Contains("--layouts");
var markdown = args.Contains("--markdown");
var snapshot = Array.IndexOf(args, "--snapshot");
if (snapshot == args.Length - 1 && snapshot >= 0)
    throw new ArgumentException("Expected a PNG path after --snapshot.");
new GalleryWindow(styled, layouts, controls, markdown).Run("Hexa UI Gallery",
    narrow ? NarrowWidth : WindowWidth, narrow ? NarrowHeight : WindowHeight,
    snapshot < 0 ? null : args[snapshot + 1]);

internal sealed class GalleryWindow(bool styled, bool layouts, bool controls, bool markdown) : DesktopWindow
{
    private GalleryTheme? _theme;
    private Gallery _gallery = null!;
    private MarkdownView? _notes;

    protected override void Configure()
    {
        _theme = styled ? GalleryTheme.Load() : null;
        _theme?.Apply();
    }

    protected override void Ready()
    {
        _gallery = new Gallery(styled, layouts, controls);
        if (markdown)
            _notes = new MarkdownView();
    }

    protected override bool Draw()
    {
        var light = _gallery.Light;
        _gallery.Draw();
        if (light != _gallery.Light)
            GalleryTheme.SetColors(_gallery.Light, _theme);
        if (_notes is not null)
        {
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize / 2, ImGuiCond.Once);
            var open = true;
            using var window = ImGuiRaii.Window("Markdown", ref open);
            if (window)
                _notes.Draw("# Hexa UI\n\n**Optional package** with a cached document.\n\n```csharp\nvar cards = new Ui().GridColumns(3);\n```");
            if (!open)
                _notes = null;
        }
        return _gallery.Animating;
    }
}
