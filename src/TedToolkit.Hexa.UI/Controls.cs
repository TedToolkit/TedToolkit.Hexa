using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>One literal run of text in a host-supplied color or font.</summary>
public readonly record struct TextRun(string Text, Vector4? Color = null, ImFontPtr Font = default);

public readonly ref partial struct Ui
{
    /// <summary>Opens a native table. Guard the scope before drawing cells.</summary>
    public ImGuiRaii.TableDisposable0 Table(string id, int columns, ImGuiTableFlags flags = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        return ImGuiRaii.Table(id, columns, flags);
    }

    /// <summary>Starts the next table cell, advancing rows automatically.</summary>
    public bool Cell() => ImGui.TableNextColumn();

    /// <summary>Opens a tree node. Draw children only when expanded.</summary>
    public ImGuiRaii.TreeNodeDisposable0 Tree(string label) => ImGuiRaii.TreeNode(label);

    /// <summary>Starts a native tab bar.</summary>
    public ImGuiRaii.TabBarDisposable0 Tabs(string id) => ImGuiRaii.TabBar(id);

    /// <summary>Starts a tab in the current tab bar.</summary>
    public ImGuiRaii.TabItemDisposable0 Tab(string label, bool select = false) =>
        ImGuiRaii.TabItem(label, select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);

    /// <summary>Starts a menu inside a popup or menu bar.</summary>
    public ImGuiRaii.MenuDisposable0 Menu(string label) => ImGuiRaii.Menu(label);

    /// <summary>Submits a menu action once.</summary>
    public bool MenuItem(string label, bool selected = false, bool enabled = true) =>
        ImGui.MenuItem(label, selected, enabled);

    /// <summary>Requests a popup or dialog in the current ID scope.</summary>
    public void OpenPopup(string id) => ImGui.OpenPopup(id);

    /// <summary>Enters an open popup.</summary>
    public ImGuiRaii.PopupDisposable0 Popup(string id) => ImGuiRaii.Popup(id);

    /// <summary>Enters a blocking dialog. Close it with ClosePopup from inside the scope.</summary>
    public ImGuiRaii.PopupDisposable0 Dialog(string title) =>
        new(ImGui.BeginPopupModal(title, ImGuiWindowFlags.AlwaysAutoResize));

    /// <summary>Dismisses the active popup or dialog.</summary>
    public void ClosePopup() => ImGui.CloseCurrentPopup();

    /// <summary>Creates an RGBA editor with an optional inline picker.</summary>
    public ColorPickerBuilder ColorPicker(string label, bool inline = false) => new(label, inline);

    /// <summary>Draws a glyph in a host-provided icon font or the current merged font.</summary>
    public void Icon(string glyph, ImFontPtr font = default, Vector4? color = null)
    {
        using var scope = ImGuiRaii.Font(font, 0, enable: !font.IsNull);
        Text(glyph, color);
    }

    /// <summary>Draws adjacent literal runs on one line. Cache the runs on the owning view.</summary>
    public void RichText(ReadOnlySpan<TextRun> runs)
    {
        for (var i = 0; i < runs.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0, 0);
            ref readonly var run = ref runs[i];
            Icon(run.Text, run.Font, run.Color);
        }
    }
}

/// <summary>A native color editor or full picker.</summary>
public readonly struct ColorPickerBuilder
{
    private readonly string _label;
    private readonly bool _inline;

    internal ColorPickerBuilder(string label, bool inline) => (_label, _inline) = (label, inline);

    /// <summary>Submits once and writes back an edited RGBA value.</summary>
    public bool Changed(ref Vector4 color) =>
        _inline ? ImGui.ColorPicker4(_label, ref color) : ImGui.ColorEdit4(_label, ref color);
}
