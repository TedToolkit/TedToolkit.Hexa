using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class Gallery
{
    private const int ConversationCount = 10_000;
    private const int WideLayoutEm = 45;
    private const int NarrowListLines = 18;
    private const int NarrowDetailsLines = 34;
    private const float ListWidthShare = 0.4f;
    private const int PreviewLines = 4;
    private const int GapStep = 2;
    private const int MaximumGap = 24;
    private readonly string[] _names = new string[ConversationCount];
    private readonly int[] _matches = new int[ConversationCount];
    private readonly bool _styled;
    private int _count;
    private int _selected;
    private readonly int _defaultGap = (int)ImGui.GetStyle().ItemSpacing.X;
    private readonly (int Value, string Text)[] _spacing;
    private int _gap;
    private bool _extra;
    private bool _scrollToTop;
    private string _query = "";
    private string _draft = "";
    private string? _last;

    internal bool Light { get; private set; }

    internal Gallery(bool styled)
    {
        _styled = styled;
        _spacing = [(_defaultGap, "Standard"), (_defaultGap / 2, "Compact"), (_defaultGap * 2, "Spacious")];
        for (var i = 0; i < _names.Length; i++)
            _names[i] = $"Conversation {i + 1:D5}";
        Reset();
    }

    private void Reset()
    {
        _query = _draft = "";
        _last = null;
        _gap = _defaultGap;
        Light = false;
        _extra = true;
        Search();
    }

    internal void Draw()
    {
        var ui = new Ui();
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
        using var window = ImGuiRaii.Window("Hexa", ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        if (!window)
            return;

        var header = ui.Row();
        header.Text("HEXA   /   UI Gallery");
        header.Spacer();
        var theme = header.Button(Light ? "Dark theme###theme" : "Light theme###theme");
        var reset = header.Button("Reset").Tooltip("Restore the sample to its initial state");
        if (_styled)
        {
            theme.Ghost();
            reset.Danger();
        }
        header.Draw();
        if (theme.Clicked)
            Light = !Light;
        if (reset.Clicked)
            Reset();

        ImGui.Separator();
        ImGui.Spacing();
        var available = ImGui.GetContentRegionAvail();
        var wide = available.X >= ImGui.GetFontSize() * WideLayoutEm;
        using (var pane = ImGuiRaii.Child("Library", new Vector2(wide ? available.X * ListWidthShare : 0,
                   wide ? 0 : ImGui.GetTextLineHeightWithSpacing() * NarrowListLines), ImGuiChildFlags.Borders))
        {
            if (pane)
                Library(ui);
        }
        if (wide)
            ImGui.SameLine();
        using var details = ImGuiRaii.Child("Details", new Vector2(0, wide ? 0 : ImGui.GetTextLineHeightWithSpacing() * NarrowDetailsLines),
            ImGuiChildFlags.Borders);
        if (details)
            Details(ui);
    }

    private void Library(Ui ui)
    {
        ImGui.SeparatorText("Conversations");
        var row = ui.Row();
        var query = row.Edit(ui.TextInput("##query").Placeholder("Filter by number"), _query);
        var find = row.Button("Find");
        if (_styled)
            find.Primary();
        row.Draw();
        if (query.Changed)
            _query = query.Value;
        if (query.Submitted || find.Clicked)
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

    private void Details(Ui ui)
    {
        ImGui.SeparatorText("Composer");
        ui.Text(_names[_selected]);
        ui.TextArea("##message").Draw(ref _draft);
        var actions = ui.Row(_gap);
        var clear = actions.Button("Clear").Disabled(_draft.Length == 0);
        actions.Spacer();
        var example = _extra ? actions.Button("Example") : default;
        var send = actions.Button("Send").Disabled(string.IsNullOrWhiteSpace(_draft));
        if (_styled)
        {
            clear.Ghost();
            send.Primary();
        }
        actions.Draw();
        if (clear.Clicked)
            _draft = "";
        if (_extra && example.Clicked)
            _draft = "Could we review the layout together?";
        if (send.Clicked)
        {
            _last = _draft;
            _draft = "";
        }

        using (var preview = ImGuiRaii.Child("Last local message", new Vector2(0, ImGui.GetTextLineHeightWithSpacing() * PreviewLines)))
        {
            if (preview)
            {
                using var wrap = ImGuiRaii.TextWrapPos(0);
                ui.Text(_last ?? "No messages yet");
            }
        }

        ImGui.SeparatorText("Layout settings");
        ui.CheckBox("Show example action").Draw(ref _extra);
        ui.Select("Spacing", _spacing).Draw(ref _gap);
        ui.Slider("Gap").Range(0, MaximumGap).Step(GapStep).Draw(ref _gap);
        ui.Text("Resize the window to see the narrow layout.");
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
