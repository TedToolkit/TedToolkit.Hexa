using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI.Styles;

/// <summary>Optional single-item colors sampled from the current ImGui context.</summary>
public static class SemanticColors
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Color(ImGuiCol slot) => ImGui.GetStyle().Colors[(int)slot];

    private static uint Pack(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color);

    private static ButtonColors Filled(Vector4 fill)
    {
        // Relative brightness selects a contrasting label on light and dark fills.
        var brightness = Vector3.Dot(new Vector3(fill.X, fill.Y, fill.Z), new Vector3(.2126f, .7152f, .0722f));
        var darkInk = brightness > .55f;
        var ink = darkInk ? Vector4.UnitW : Vector4.One;
        const float hoverMix = .10f, pressMix = .18f;
        var hover = Vector4.Lerp(fill, ink, hoverMix);
        var press = Vector4.Lerp(fill, darkInk ? Vector4.One : Vector4.UnitW, pressMix);
        return new(Pack(fill), Pack(hover), Pack(press), Pack(ink));
    }

    private static ButtonColors Subtle(bool border = false, bool link = false) =>
        new(0, Pack(Color(ImGuiCol.ButtonHovered)), Pack(Color(ImGuiCol.FrameBgActive)),
            Pack(Color(link ? ImGuiCol.TextLink : ImGuiCol.Text)), border);

    private static ButtonColors Neutral() =>
        new(Pack(Color(ImGuiCol.Button)), Pack(Color(ImGuiCol.ButtonHovered)),
            Pack(Color(ImGuiCol.FrameBgActive)), Pack(Color(ImGuiCol.Text)));

    /// <summary>Use a neutral secondary action.</summary>
    public static ButtonBuilder Secondary(this in ButtonBuilder button, bool enabled = true) =>
        enabled ? button.Colors(Neutral()) : button;

    /// <inheritdoc cref="Secondary(in ButtonBuilder, bool)"/>
    public static RowButton Secondary(this RowButton button, bool enabled = true) =>
        enabled ? button.Colors(Neutral()) : button;

    /// <summary>Use a transparent fill with a native frame border.</summary>
    public static ButtonBuilder Outline(this in ButtonBuilder button, bool enabled = true) =>
        enabled ? button.Colors(Subtle(border: true)) : button;

    /// <inheritdoc cref="Outline(in ButtonBuilder, bool)"/>
    public static RowButton Outline(this RowButton button, bool enabled = true) =>
        enabled ? button.Colors(Subtle(border: true)) : button;

    /// <summary>Use the native link text color and a transparent idle fill.</summary>
    public static ButtonBuilder Link(this in ButtonBuilder button, bool enabled = true) =>
        enabled ? button.Colors(Subtle(link: true)) : button;

    /// <inheritdoc cref="Link(in ButtonBuilder, bool)"/>
    public static RowButton Link(this RowButton button, bool enabled = true) =>
        enabled ? button.Colors(Subtle(link: true)) : button;

    private const float HeadingScale = 1.625f;
    private static float HeadingSize => ImGui.GetStyle().FontSizeBase * HeadingScale;

    /// <summary>Draw a larger title with the active font.</summary>
    public static Ui Heading(this Ui ui, string text)
    {
        if (!ui.Visible) return ui;
        using var font = ImGuiRaii.Font(default, HeadingSize);
        return ui.Text(text);
    }

    /// <inheritdoc cref="Heading(Ui, string)"/>
    public static Ui Heading(this in WindowScope window, string text) => Ui.Current.Heading(text);

    /// <inheritdoc cref="Muted(Ui, string)"/>
    public static Ui Muted(this in WindowScope window, string text) => Ui.Current.Muted(text);

    /// <summary>Measure and submit a larger title using the same font size.</summary>
    public static Layout Heading(this Layout layout, string text, int span = 1)
    {
        layout.Text(text, span: span, fontSize: HeadingSize);
        return layout;
    }

    /// <summary>Uses the host's active button color for the main action.</summary>
    public static ButtonBuilder Primary(this in ButtonBuilder button, bool enabled = true) =>
        enabled ? button.Colors(Filled(Color(ImGuiCol.ButtonActive))) : button;

    /// <inheritdoc cref="Primary(in ButtonBuilder, bool)"/>
    public static RowButton Primary(this RowButton button, bool enabled = true) =>
        enabled ? button.Colors(Filled(Color(ImGuiCol.ButtonActive))) : button;

    /// <summary>Hides the idle background while preserving native hover and press feedback.</summary>
    public static ButtonBuilder Ghost(this in ButtonBuilder button, bool enabled = true) =>
        enabled ? button.Colors(Subtle()) : button;

    /// <inheritdoc cref="Ghost(in ButtonBuilder, bool)"/>
    public static RowButton Ghost(this RowButton button, bool enabled = true) =>
        enabled ? button.Colors(Subtle()) : button;

    /// <summary>Marks a destructive action with an optional host-supplied warning color.</summary>
    public static ButtonBuilder Danger(this in ButtonBuilder button, bool enabled = true, Vector4? color = null) =>
        enabled ? button.Colors(Filled(color ?? Color(ImGuiCol.PlotLinesHovered))) : button;

    /// <inheritdoc cref="Danger(in ButtonBuilder, bool, Vector4?)"/>
    public static RowButton Danger(this RowButton button, bool enabled = true, Vector4? color = null) =>
        enabled ? button.Colors(Filled(color ?? Color(ImGuiCol.PlotLinesHovered))) : button;

    /// <summary>Uses the host's secondary text color for a literal caption.</summary>
    public static Ui Muted(this Ui ui, string text) => ui.Text(text, Color(ImGuiCol.TextDisabled));

    /// <inheritdoc cref="Muted(Ui, string)"/>
    public static Layout Muted(this Layout layout, string text) => layout.Text(text, color: Color(ImGuiCol.TextDisabled));
}
