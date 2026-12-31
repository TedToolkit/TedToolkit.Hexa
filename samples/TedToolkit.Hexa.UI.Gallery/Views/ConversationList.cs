using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class ConversationList
{
    private const int ConversationCount = 10_000;
    private readonly string[] _names = new string[ConversationCount];
    private readonly int[] _matches = new int[ConversationCount];
    private readonly bool _styled;
    private int _count;
    private int _selected;
    private bool _scrollToTop;
    private string _query = "";

    internal ConversationList(bool styled)
    {
        _styled = styled;
        for (var i = 0; i < _names.Length; i++)
            _names[i] = $"Conversation {i + 1:D5}";
        Reset();
    }

    internal string SelectedTitle => _names[_selected];

    internal void Reset()
    {
        _query = "";
        Search();
    }

    internal void Draw()
    {
        var ui = new Ui();
        ImGui.SeparatorText("Conversations");
        RowInput query;
        RowButton find;
        using (var row = ui.Row())
        {
            query = row.Edit(ui.TextInput("##query").Placeholder("Filter by number"), _query);
            find = row.Button("Find");
            if (_styled)
                find.Primary();
        }
        if (query.Changed)
            _query = query.Value;
        if (query.Submitted || find.Clicked())
            Search();

        const string hint = "10,000 rows   /   Enter to filter";
        if (_styled)
            ui.Muted(hint);
        else
            ui.Text(hint);
        using var area = ImGuiRaii.Child("Results", Vector2.Zero);
        if (!area)
            return;
        if (_scrollToTop)
        {
            ImGui.SetScrollY(0);
            _scrollToTop = false;
        }
        if (_count == 0)
            ui.Text("No results");
        var pitch = ImGui.GetTextLineHeightWithSpacing();
        foreach (var index in ui.VisibleRows(_count, pitch))
        {
            var id = _matches[index];
            using var key = ui.Key(id);
            if (ImGui.Selectable(_names[id], _selected == id))
                _selected = id;
        }
    }

    private void Search()
    {
        _count = 0;
        for (var i = 0; i < _names.Length; i++)
        {
            if (_names[i].Contains(_query, StringComparison.OrdinalIgnoreCase))
                _matches[_count++] = i;
        }
        if (_count > 0)
            _selected = _matches[0];
        _scrollToTop = true;
    }
}
