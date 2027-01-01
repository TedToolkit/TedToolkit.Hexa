using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;
using TedToolkit.Hexa.UI.Markdown;
using TedToolkit.Hexa.UI.SDL3;
using TedToolkit.Hexa.UI.Themes;

const int WindowWidth = 980;
const int NarrowWidth = 480;
const int NarrowHeight = 760;
const int WindowHeight = 640;
var narrow = args.Contains("--narrow");
var styled = args.Contains("--styled");
var controls = args.Contains("--controls");
var functions = args.Contains("--functions");
var layouts = controls || functions || args.Contains("--layouts");
var markdown = args.Contains("--markdown");
var snapshot = Array.IndexOf(args, "--snapshot");
if (snapshot == args.Length - 1 && snapshot >= 0)
    throw new ArgumentException("Expected a PNG path after --snapshot.");
bool editor = args.Contains("--editor");
if (editor || args.Contains("--viewport"))
{
    var driver = args.Contains("--vulkan") ? "vulkan" : args.Contains("--d3d12") ? "direct3d12" : null;
    new ModelWindow(driver, !editor && args.Contains("--assembly"), editor).Run("Hexa Mesh Gallery",
        narrow ? NarrowWidth : editor ? 1240 : WindowWidth, editor ? NarrowHeight : WindowHeight,
        snapshot < 0 ? null : args[snapshot + 1]);
    return;
}
if (args.Contains("--history"))
{
    new HistoryWindow().Run("Hexa History", narrow ? NarrowWidth : WindowWidth,
        narrow ? NarrowHeight : WindowHeight, snapshot < 0 ? null : args[snapshot + 1]);
    return;
}
var jade = args.Contains("--jade");
var indigo = args.Contains("--indigo");
if (jade && indigo)
    throw new ArgumentException("Choose one preset.");
if (jade || indigo)
{
    const int PreferencesWidth = 772;
    const int PreferencesHeight = 368;
    new PreferencesWindow(jade).Run("Hexa Preferences", narrow ? NarrowWidth : PreferencesWidth,
        narrow ? NarrowHeight : PreferencesHeight, snapshot < 0 ? null : args[snapshot + 1]);
    return;
}

new GalleryWindow(styled, layouts, controls, markdown, functions, args.Contains("--tree")).Run("Hexa UI Gallery",
    narrow ? NarrowWidth : WindowWidth, narrow ? NarrowHeight : WindowHeight,
    snapshot < 0 ? null : args[snapshot + 1]);

internal sealed class HistoryWindow : DesktopWindow
{
    private readonly History _history = new();

    protected override unsafe void Configure()
    {
        GalleryTheme.Load().Apply();
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc");
        var io = ImGui.GetIO();
        if (File.Exists(path)) io.FontDefault = io.Fonts.AddFontFromFileTTF(path, 16);
    }

    protected override bool Draw() => _history.Draw();
}

internal sealed class GalleryWindow(bool styled, bool layouts, bool controls, bool markdown, bool functions, bool tree) : DesktopWindow
{
    private ModelTree? _tree;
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
        if (tree)
        {
            _tree = new ModelTree(styled);
            return;
        }
        _gallery = new Gallery(styled, layouts, controls, functions);
        if (markdown)
            _notes = new MarkdownView();
    }

    protected override bool Draw()
    {
        if (_tree is not null)
        {
            _tree.Draw();
            return false;
        }
        var light = _gallery.Light;
        _gallery.Draw();
        if (light != _gallery.Light)
            GalleryTheme.SetColors(_gallery.Light, _theme);
        if (_notes is not null)
        {
            var size = ImGui.GetIO().DisplaySize / 2;
            var open = true;
            using var window = Ui.Window("Markdown").Size(size.X, size.Y).Draw(ref open);
            if (window.Visible)
                _notes.Draw("# Hexa UI\n\n**Optional package** with a cached document.\n\n```csharp\nusing var cards = Ui.Current.Grid().Columns(3);\n```");
            if (!open)
                _notes = null;
        }
        return _gallery.Animating;
    }
}

internal sealed class PreferencesWindow(bool jade) : DesktopWindow
{
    private readonly Preferences _preferences = new();
    private bool _chinese;
    private ImFontPtr _bold;

    protected override unsafe void Configure()
    {
        (jade ? Theme.Jade : Theme.Indigo).Apply();
        var font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc");
        var bold = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyhbd.ttc");
        var size = ImGui.GetStyle().FontSizeBase;
        var fonts = ImGui.GetIO().Fonts;
        _chinese = File.Exists(font) && fonts.AddFontFromFileTTF(font, size) != null;
        if (_chinese && File.Exists(bold))
            _bold = fonts.AddFontFromFileTTF(bold, size);
    }

    protected override bool Draw()
    {
        _preferences.Draw(jade, _chinese, _bold);
        return false;
    }
}
