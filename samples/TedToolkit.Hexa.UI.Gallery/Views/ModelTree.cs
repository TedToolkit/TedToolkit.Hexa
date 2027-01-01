using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class ModelTree
{
    private const int Count = 10_000;
    private readonly bool _styled;
    private readonly TreeViewState _tree = new();
    private readonly TreeItem[] _parts = new TreeItem[Count];
    private readonly TreeItem[] _matches = new TreeItem[Count];
    private readonly int[] _groups = [0, 5, 10];
    private int? _selected = 2;
    private float _share = 0.41f;
    private string _query = "";
    private bool _reverse, _scrollToTop;

    internal ModelTree(bool styled)
    {
        _styled = styled;
        string[] names = ["Flange", "Sleeve", "Washer", "Bolt"];
        _parts[0] = new(0, "Drive unit A");
        _parts[5] = new(5, "Drive unit B");
        for (int i = 1; i <= names.Length; i++)
        {
            _parts[i] = new(i, names[i - 1], 1);
            _parts[i + 5] = new(i + 5, names[i - 1], 1);
        }
        _parts[10] = new(10, "Fasteners");
        for (int i = 11; i < Count; i++)
            _parts[i] = new(i, $"Hex bolt  {i - 10:D4}", 1);
        Refresh();
    }

    private void Refresh(bool expandMatches = true)
    {
        int count = 0;
        for (int g = 0; g < _groups.Length; g++)
        {
            int group = _groups[g];
            int end = g + 1 == _groups.Length ? Count : _groups[g + 1];
            int start = count;
            _matches[count++] = _parts[group];
            bool all = _parts[group].Label.Contains(_query, StringComparison.OrdinalIgnoreCase);
            for (int i = group + 1; i < end; i++)
            {
                var part = _parts[_reverse ? end - (i - group) : i];
                if (all || part.Label.Contains(_query, StringComparison.OrdinalIgnoreCase))
                    _matches[count++] = part;
            }
            if (count == start + 1) count = start;
        }
        _tree.SetItems(_matches.AsSpan(0, count));
        if (expandMatches)
            foreach (int group in _groups) _tree.SetExpanded(group, true);
        _scrollToTop = true;
    }

    private void Locate(int key)
    {
        _selected = key;
        if (!_tree.Contains(key))
        {
            _query = "";
            Refresh();
        }
        _scrollToTop = false;
        _tree.Reveal(key);
    }

    internal void Draw()
    {
        using var window = Ui.Window("Model browser").FillViewport().Borderless().Draw();
        using (var bar = window.Row())
        {
            bar.Text("HEXA   /   Model browser").Spacer();
            if (bar.Button("Last bolt").Clicked()) Locate(Count - 1);
            if (bar.Button("Reveal").Primary(_styled).Clicked() && _selected is int selected) Locate(selected);
        }
        window.Separator().Spacing();
        bool narrow = window.Available.X < window.FontSize * 42;
        var panes = window.Split("model").Border().Stacked(narrow).MinSizes(230, 220).Draw(ref _share);
        using (var left = panes.First())
        {
            left.Separator("Assembly");
            if (left.TextInput("##filter").Placeholder("Filter parts").Changed(ref _query)) Refresh();
            if (left.CheckBox("Reverse part order", ref _reverse)) Refresh(expandMatches: false);
            using var list = left.Child().Draw();
            if (_scrollToTop && list.ScrollToTop()) _scrollToTop = false;
            if (_tree.VisibleCount == 0) list.Text("No matching parts");
            list.TreeView("parts", _tree).Draw(ref _selected);
        }
        using var details = panes.Second();
        if (!details.Visible || _selected is not int key) return;
        var part = _parts[key];
        details.Separator("Selection");
        if (part.Depth > 0)
            details.Text(_parts[key < 5 ? 0 : key < 10 ? 5 : 10].Label);
        if (_styled) details.Heading(part.Label);
        else details.Text(part.Label);
        Span<byte> buffer = stackalloc byte[32];
        details.Text("Key").SameLine();
        if (key.TryFormat(buffer, out int length)) details.Text(buffer[..length]);
        if (!_tree.Contains(key)) details.WrappedText("Hidden by filter. Reveal clears the filter.");
        details.Spacing().Separator("Tree");
        if (_tree.VisibleCount.TryFormat(buffer, out length, "N0")) details.Text(buffer[..length]);
        details.SameLine().Text("rows   /").SameLine();
        if (_tree.SubmittedCount.TryFormat(buffer, out length)) details.Text(buffer[..length]);
        details.SameLine().Text("submitted");
        details.Spacing().Separator("Keyboard");
        using var keys = details.Grid(2);
        keys.Cell().Text("Up / Down");
        keys.Cell().Text("Move focus");
        keys.Cell().Text("Left / Right");
        keys.Cell().Text("Collapse or expand");
        keys.Cell().Text("Enter / Space");
        keys.Cell().Text("Select");
    }
}
