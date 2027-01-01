using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Ui
{
    /// <summary>Prepare a virtualized tree in the current scrolling region.</summary>
    public TreeViewBuilder TreeView(string id, TreeViewState state) => new(id, state);
}

/// <summary>Draws tree rows using stable integer keys.</summary>
public readonly struct TreeViewBuilder
{
    private readonly string _id;
    private readonly TreeViewState _state;

    internal TreeViewBuilder(string id, TreeViewState state)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(state);
        _id = id;
        _state = state;
    }

    /// <summary>Write the selected key back and continue in the current UI scope.</summary>
    public Ui Draw(scoped ref int? selected)
    {
        Changed(ref selected);
        return Ui.Current;
    }

    /// <summary>Return true only when activating a different key. Expansion preserves selection.</summary>
    public bool Changed(scoped ref int? selected)
    {
        var before = selected;
        Submit(ref selected, null);
        return before != selected;
    }

    /// <summary>Show application-owned membership and report any activated row, including a selected one.
    /// The caller decides whether to replace, extend or toggle the set after submission.</summary>
    public bool Activated(IReadOnlySet<int> selected, out int key)
    {
        ArgumentNullException.ThrowIfNull(selected);
        int? hit = null;
        Submit(ref hit, selected);
        key = hit.GetValueOrDefault();
        return hit.HasValue;
    }

    private void Submit(scoped ref int? selected, IReadOnlySet<int>? members)
    {
        if (_state is null) throw new InvalidOperationException("Create a tree with Ui.TreeView(id, state).");
        _state.SubmittedCount = 0;
        if (WindowScope.Hidden) return;
        using var tree = ImGuiRaii.ID(_id);
        int count = _state.VisibleCount;
        int reveal = _state.TakeReveal();
        float font = ImGui.GetFontSize();
        float indent = ImGui.GetStyle().IndentSpacing;
        var textOffset = new Vector2(font + ImGui.GetStyle().ItemInnerSpacing.X, 0);
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        var draw = ImGui.GetWindowDrawList();
        // Row membership stays fixed while the clipper is active. Apply expansion next frame.
        foreach (int row in new VisibleRows(count, ImGui.GetTextLineHeightWithSpacing(), reveal))
        {
            _state.SubmittedCount++;
            int index = _state.IndexAt(row);
            var item = _state.ItemAt(index);
            bool branch = _state.HasChildren(index);
            bool open = branch && _state.ExpandedAt(index);
            using var key = ImGuiRaii.ID(item.Key);
            var arrow = ImGui.GetCursorScreenPos() + new Vector2(item.Depth * indent, 0);
            if (row == reveal) ImGui.SetKeyboardFocusHere();
            bool pressed = ImGui.Selectable("##row", members?.Contains(item.Key) ?? (selected == item.Key));
            if (row == reveal) ImGui.SetScrollHereY(0.5f);
            if (pressed)
            {
                float x = ImGui.GetMousePos().X - arrow.X;
                if (branch && x >= 0 && x < font && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.IsItemHovered())
                    _state.SetExpanded(item.Key, !open);
                else
                    selected = item.Key;
            }
            if (ImGui.IsItemFocused())
            {
                bool right = ImGui.IsKeyPressed(ImGuiKey.RightArrow);
                if (right || ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
                {
                    ImGuiP.NavMoveRequestCancel();
                    _state.Navigate(index, right);
                }
            }
            if (!ImGui.IsItemVisible()) continue;
            if (branch)
                ImGuiP.RenderArrow(draw, arrow, color, open ? ImGuiDir.Down : ImGuiDir.Right);
            draw.AddText(arrow + textOffset, color, item.Label);
        }
    }
}
