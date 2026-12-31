using System.Globalization;
using System.Numerics;
using System.Text.Json;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Themes;

/// <summary>Control and surface spacing.</summary>
public enum Density
{
    /// <summary>Desktop preferences and forms.</summary>
    Comfortable,
    /// <summary>Shorter rows for dense tools.</summary>
    Compact
}

/// <summary>Corner radius preset.</summary>
public enum Rounding
{
    /// <summary>Square corners.</summary>
    None,
    /// <summary>Subtle curves.</summary>
    Medium,
    /// <summary>Rounded cards and controls.</summary>
    Large
}

/// <summary>Immutable theme settings. Applying changes only the current ImGui context.</summary>
public readonly record struct Theme
{
    private readonly bool _jade;
    private bool DarkMode { get; init; }
    private Density Spacing { get; init; }
    private Rounding Corners { get; init; }
    private int? AccentRgb { get; init; }
    private float TextSize { get; init; }
    private const float DefaultSize = 16;

    private Theme(bool jade)
    {
        _jade = jade;
        DarkMode = !jade;
        Corners = jade ? Themes.Rounding.Large : Themes.Rounding.Medium;
        TextSize = DefaultSize;
    }

    /// <summary>Soft jade green, light by default.</summary>
    public static Theme Jade => new(true);

    /// <summary>Indigo violet, dark by default.</summary>
    public static Theme Indigo => new(false);

    /// <summary>Use light surfaces and dark text.</summary>
    public Theme Light() => this with { DarkMode = false };

    /// <summary>Use dark surfaces and light text.</summary>
    public Theme Dark() => this with { DarkMode = true };

    /// <summary>Replace the primary RGB color, for example 0x007862.</summary>
    public Theme Accent(int rgb)
    {
        if ((uint)rgb > 0xffffff)
            throw new ArgumentOutOfRangeException(nameof(rgb));
        return this with { AccentRgb = rgb };
    }

    /// <summary>Set the spacing scale.</summary>
    public Theme Density(Density density) => Enum.IsDefined(density)
        ? this with { Spacing = density } : throw new ArgumentOutOfRangeException(nameof(density));

    /// <summary>Set the corner radius preset.</summary>
    public Theme Rounding(Rounding rounding) => Enum.IsDefined(rounding)
        ? this with { Corners = rounding } : throw new ArgumentOutOfRangeException(nameof(rounding));

    /// <summary>Set the logical font size. The host provides the font.</summary>
    public Theme FontSize(float size) => float.IsFinite(size) && size > 0
        ? this with { TextSize = size } : throw new ArgumentOutOfRangeException(nameof(size));

    /// <summary>Load a preset and optional overrides from a JSON file at startup.</summary>
    public static Theme Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var json = document.RootElement;
        var theme = json.GetProperty("preset").GetString() switch
        {
            "Jade" => Jade,
            "Indigo" => Indigo,
            _ => throw new InvalidDataException("Expected Jade or Indigo.")
        };
        if (json.TryGetProperty("mode", out var mode))
            theme = mode.GetString() switch
            {
                "Dark" => theme.Dark(),
                "Light" => theme.Light(),
                _ => throw new InvalidDataException("Expected Light or Dark.")
            };
        if (json.TryGetProperty("accent", out var color))
        {
            if (color.GetString() is not { Length: 7 } hex || hex[0] != '#' ||
                !int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
                throw new InvalidDataException("Expected an accent in #RRGGBB format.");
            theme = theme.Accent(rgb);
        }
        if (json.TryGetProperty("density", out var density))
            theme = theme.Density(Enum.Parse<Density>(density.GetString()!));
        if (json.TryGetProperty("rounding", out var rounding))
            theme = theme.Rounding(Enum.Parse<Rounding>(rounding.GetString()!));
        if (json.TryGetProperty("fontSize", out var size))
            theme = theme.FontSize(size.GetSingle());
        return theme;
    }

    /// <summary>Set absolute style metrics and palette before the first frame or between frames.</summary>
    public void Apply(float scale = 1)
    {
        if (!float.IsFinite(scale) || scale <= 0)
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (ImGui.GetCurrentContext().IsNull)
            throw new InvalidOperationException("Create the host ImGui context before applying a theme.");
        var style = ImGui.GetStyle();
        var compact = Spacing == Themes.Density.Compact;
        var size = TextSize == 0 ? DefaultSize : TextSize;
        var unit = scale * size / DefaultSize;
        var (frame, child) = Corners switch
        {
            Themes.Rounding.Large => (10, 18),
            Themes.Rounding.Medium => (7, 13),
            _ => (0, 0)
        };
        style.FontSizeBase = size;
        style.FrameRounding = frame * unit;
        style.GrabRounding = style.FrameRounding;
        style.ChildRounding = child * unit;
        style.PopupRounding = style.FrameRounding;
        style.ScrollbarRounding = style.FrameRounding;
        style.WindowBorderSize = 0;
        style.ChildBorderSize = scale;
        style.WindowPadding = (compact ? new Vector2(16, 12) : new Vector2(32, 24)) * unit;
        style.FramePadding = (compact ? new Vector2(10, 3) : new Vector2(16, 6)) * unit;
        style.ItemSpacing = (compact ? new Vector2(8, 6) : new Vector2(12, 13)) * unit;
        style.ItemInnerSpacing = (compact ? new Vector2(6, 4) : new Vector2(10, 6)) * unit;
        ApplyColors();
    }

    private static Vector4 Rgb(int rgb) => new((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

    private void ApplyColors()
    {
        if (DarkMode) ImGui.StyleColorsDark();
        else ImGui.StyleColorsLight();

        var colors = ImGui.GetStyle().Colors;
        var accent = Rgb(AccentRgb ?? (_jade ? 0x006b59 : 0x6555cb));
        var text = Rgb(DarkMode ? 0xf5f5ff : 0x162e2f);
        var panel = Rgb(DarkMode ? (_jade ? 0x1c302d : 0x222335) : 0xffffff);
        var muted = Rgb(DarkMode ? 0xb4b6cf : 0x506966);
        var background = Rgb(DarkMode ? (_jade ? 0x10221e : 0x141521) : (_jade ? 0xf0f6f5 : 0xf3f2fa));
        var border = Rgb(DarkMode ? (_jade ? 0x354d48 : 0x38384f) : (_jade ? 0xdce7e5 : 0xe0deed));
        var mark = AccentRgb.HasValue ? Vector4.Lerp(accent, text, DarkMode ? .5f : .2f) :
            Rgb(DarkMode ? (_jade ? 0x8ae2cc : 0xcbc1ff) : (_jade ? 0x026454 : 0x5342b9));
        var tint = AccentRgb.HasValue ? Vector4.Lerp(panel, accent, DarkMode ? .30f : .12f) :
            Rgb(DarkMode ? (_jade ? 0x28463e : 0x3a3956) : (_jade ? 0xe1f1ee : 0xeae8f8));
        var hover = Vector4.Lerp(panel, accent, DarkMode ? .48f : .22f);
        var selected = Vector4.Lerp(panel, accent, DarkMode ? .64f : .32f);
        colors[(int)ImGuiCol.WindowBg] = background;
        colors[(int)ImGuiCol.ChildBg] = panel;
        colors[(int)ImGuiCol.PopupBg] = panel;
        colors[(int)ImGuiCol.Text] = text;
        colors[(int)ImGuiCol.TextDisabled] = muted;
        colors[(int)ImGuiCol.Border] = colors[(int)ImGuiCol.Separator] = border;
        colors[(int)ImGuiCol.BorderShadow] = new Vector4(0, 0, 0, DarkMode ? .18f : .04f);
        colors[(int)ImGuiCol.FrameBg] = colors[(int)ImGuiCol.Button] = tint;
        colors[(int)ImGuiCol.FrameBgHovered] = colors[(int)ImGuiCol.ButtonHovered] = hover;
        colors[(int)ImGuiCol.FrameBgActive] = selected;
        colors[(int)ImGuiCol.ButtonActive] = accent;
        colors[(int)ImGuiCol.TextLink] = colors[(int)ImGuiCol.CheckMark] = mark;
        colors[(int)ImGuiCol.SliderGrab] = colors[(int)ImGuiCol.SliderGrabActive] = mark;
        colors[(int)ImGuiCol.Tab] = colors[(int)ImGuiCol.Header] = tint;
        colors[(int)ImGuiCol.TabHovered] = colors[(int)ImGuiCol.HeaderHovered] = hover;
        colors[(int)ImGuiCol.TabSelected] = colors[(int)ImGuiCol.HeaderActive] = selected;
        colors[(int)ImGuiCol.TabSelectedOverline] = colors[(int)ImGuiCol.NavCursor] = mark;
        colors[(int)ImGuiCol.TextSelectedBg] = mark with { W = .30f };
        colors[(int)ImGuiCol.PlotLinesHovered] = Rgb(DarkMode ? 0xae354f : 0xb42d42);
    }
}
