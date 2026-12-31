using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Ui
{
    /// <summary>Opens a native table. Guard the scope before drawing cells.</summary>
    public ImGuiRaii.TableDisposable0 Table(string id, int columns, ImGuiTableFlags flags = default)
    {
        if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        if (!Visible) return default;
        return ImGuiRaii.Table(id, columns, flags);
    }

    /// <summary>Starts the next table cell, advancing rows automatically.</summary>
    public bool Cell() => Visible && ImGui.TableNextColumn();

    /// <summary>Opens a tree node. Draw children only when expanded.</summary>
    public ImGuiRaii.TreeNodeDisposable0 Tree(string label) => !Visible ? default : ImGuiRaii.TreeNode(label);

    /// <summary>Starts a native tab bar.</summary>
    public ImGuiRaii.TabBarDisposable0 Tabs(string id) => !Visible ? default : ImGuiRaii.TabBar(id);

    /// <summary>Starts a tab in the current tab bar.</summary>
    public ImGuiRaii.TabItemDisposable0 Tab(string label, bool select = false) =>
        !Visible ? default : ImGuiRaii.TabItem(label, select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);

    /// <summary>Starts a menu inside a popup or menu bar.</summary>
    public ImGuiRaii.MenuDisposable0 Menu(string label) => !Visible ? default : ImGuiRaii.Menu(label);

    /// <summary>Submits a menu action once.</summary>
    public bool MenuItem(string label, bool selected = false, bool enabled = true) =>
        Visible && ImGui.MenuItem(label, selected, enabled);

    /// <summary>Requests a popup or dialog in the current ID scope.</summary>
    public void OpenPopup(string id) { if (Visible) ImGui.OpenPopup(id); }

    /// <summary>Enters an open popup.</summary>
    public ImGuiRaii.PopupDisposable0 Popup(string id) => !Visible ? default : ImGuiRaii.Popup(id);

    /// <summary>Enters a blocking dialog. Close it with ClosePopup from inside the scope.</summary>
    public ImGuiRaii.PopupDisposable0 Dialog(string title) =>
        !Visible ? default : new(ImGui.BeginPopupModal(title, ImGuiWindowFlags.AlwaysAutoResize));

    /// <summary>Dismisses the active popup or dialog.</summary>
    public void ClosePopup() { if (Visible) ImGui.CloseCurrentPopup(); }

    /// <summary>Creates an RGBA editor with an optional inline picker.</summary>
    public ColorPickerBuilder ColorPicker(string label, bool inline = false) => new(label, inline);
}

/// <summary>A native color editor or full picker.</summary>
public readonly struct ColorPickerBuilder
{
    private readonly string _label;
    private readonly bool _inline;

    internal ColorPickerBuilder(string label, bool inline) => (_label, _inline) = (label, inline);

    /// <summary>Submits once and writes back an edited RGBA value.</summary>
    public bool Changed(ref Vector4 color) =>
        Ui.Current.Visible && (_inline ? ImGui.ColorPicker4(_label, ref color) : ImGui.ColorEdit4(_label, ref color));
}
