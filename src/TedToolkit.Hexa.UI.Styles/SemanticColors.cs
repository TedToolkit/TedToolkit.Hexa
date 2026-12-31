using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Styles;

/// <summary>Optional single-item colors sampled from the current ImGui context.</summary>
public static class SemanticColors
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Color(ImGuiCol slot) => ImGui.GetStyle().Colors[(int)slot];

    /// <summary>Uses the host's active button color for the main action.</summary>
    public static ButtonBuilder Primary(this ButtonBuilder button) => button.Background(Color(ImGuiCol.ButtonActive));

    /// <inheritdoc cref="Primary(ButtonBuilder)"/>
    public static RowButton Primary(this RowButton button) => button.Background(Color(ImGuiCol.ButtonActive));

    /// <summary>Hides the idle background while preserving native hover and press feedback.</summary>
    public static ButtonBuilder Ghost(this ButtonBuilder button) => button.Background(Vector4.Zero);

    /// <inheritdoc cref="Ghost(ButtonBuilder)"/>
    public static RowButton Ghost(this RowButton button) => button.Background(Vector4.Zero);

    /// <summary>Marks a destructive action with an optional host-supplied warning color.</summary>
    public static ButtonBuilder Danger(this ButtonBuilder button, Vector4? color = null) =>
        button.Background(color ?? Color(ImGuiCol.PlotLinesHovered));

    /// <inheritdoc cref="Danger(ButtonBuilder, Vector4?)"/>
    public static RowButton Danger(this RowButton button, Vector4? color = null) =>
        button.Background(color ?? Color(ImGuiCol.PlotLinesHovered));

    /// <summary>Uses the host's secondary text color for a literal caption.</summary>
    public static void Muted(this Ui ui, string text) => ui.Text(text, Color(ImGuiCol.TextDisabled));

    /// <inheritdoc cref="Muted(Ui, string)"/>
    public static void Muted(this DeferredRow row, string text) => row.Text(text, Color(ImGuiCol.TextDisabled));

    /// <inheritdoc cref="Muted(Ui, string)"/>
    public static void Muted(this Layout layout, string text) => layout.Text(text, color: Color(ImGuiCol.TextDisabled));
}
