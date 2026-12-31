using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class Gallery
{
    private static readonly (int Value, string Text)[] Modes = [(0, "Standard"), (1, "Compact"), (2, "Spacious")];
    private readonly string[] _names = new string[10000];
    private readonly int[] _matches = new int[10000];
    private int _count;
    private int _selected;
    private int _mode;
    private int _gap = 8;
    private bool _extra = true;
    private bool _light;
    private bool _scrollToTop;
    private string _query = "";
    private string _draft = "";
    private string _last = "No messages yet";
    private bool _sent;

    internal Gallery()
    {
        for (var i = 0; i < _names.Length; i++)
            _names[i] = $"Conversation {i + 1:D5}";
        Search();
        Theme();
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

        var header = ui.Row().Gap(10).Begin();
        header.Text("HEXA   /   UI Gallery");
        header.Spacer();
        var theme = header.Button(_light ? "Dark theme###theme" : "Light theme###theme").Ghost();
        var reset = header.Button("Reset").Tooltip("Restore the sample to its initial state");
        header.Draw();
        if (theme.Clicked)
        {
            _light = !_light;
            Theme();
        }
        if (reset.Clicked)
        {
            _query = _draft = "";
            _last = "No messages yet";
            _sent = false;
            _mode = 0;
            _gap = 8;
            _extra = true;
            Search();
        }

        ImGui.Separator();
        ImGui.Spacing();
        var available = ImGui.GetContentRegionAvail();
        var wide = available.X >= ImGui.GetFontSize() * 45;
        using (var pane = ImGuiRaii.Child("Library", new Vector2(wide ? available.X * 0.39f : 0,
                   wide ? 0 : ImGui.GetFontSize() * 18), ImGuiChildFlags.Borders))
        {
            if (pane)
                Library(ui);
        }
        if (wide)
            ImGui.SameLine();
        using var details = ImGuiRaii.Child("Details", new Vector2(0, wide ? 0 : ImGui.GetFontSize() * 34),
            ImGuiChildFlags.Borders);
        if (details)
            Details(ui);
    }

    private void Library(Ui ui)
    {
        ImGui.SeparatorText("Conversations");
        var row = ui.Row().Gap(6).Begin();
        var query = row.Edit(ui.TextInput("##query").Placeholder("Filter by number"), _query);
        var find = row.Button("Find").Primary();
        row.Draw();
        if (query.Changed)
            _query = query.Value;
        if (query.Submitted || find.Clicked)
            Search();

        ui.Text("10,000 rows   /   Enter to filter").Muted().Draw();
        using var area = ImGuiRaii.Child("Results", Vector2.Zero);
        if (!area)
            return;
        if (_scrollToTop)
        {
            ImGui.SetScrollY(0);
            _scrollToTop = false;
        }
        if (_count == 0)
            ui.Text("No results").Draw();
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
        ui.Text(_names[_selected]).Muted().Draw();
        ui.TextArea("##message", 4).Draw(ref _draft);
        var actions = ui.Row().Gap(_gap).Begin();
        var clear = actions.Button("Clear").Ghost().Disabled(_draft.Length == 0);
        actions.Spacer();
        var example = _extra ? actions.Button("Example") : default;
        var send = actions.Button("Send").Primary().Disabled(string.IsNullOrWhiteSpace(_draft));
        actions.Draw();
        if (clear.Clicked)
            _draft = "";
        if (_extra && example.Clicked)
            _draft = "Could we review the layout together?";
        if (send.Clicked)
        {
            _sent = true;
            _last = _draft;
            _draft = "";
        }

        using (var preview = ImGuiRaii.Child("Last local message", new Vector2(0, ImGui.GetFontSize() * 4)))
        {
            if (preview)
            {
                using var wrap = ImGuiRaii.TextWrapPos(0);
                ui.Text(_sent ? "Local preview" : _last).Muted().Draw();
                if (_sent)
                    ui.Text(_last).Draw();
            }
        }

        ImGui.SeparatorText("Layout settings");
        using var settings = ui.Column().Gap(10).Begin();
        ui.CheckBox("Show example action").Draw(ref _extra);
        if (ui.Select("Spacing", Modes).Changed(_mode, out var mode))
        {
            _mode = mode;
            _gap = mode switch { 1 => 4, 2 => 16, _ => 8 };
        }
        ui.Slider("Gap").Range(0, 24).Step(2).Draw(ref _gap);
        ui.Text("Resize the window to see the narrow layout.").Muted().Draw();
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

    private void Theme()
    {
        if (_light)
            ImGui.StyleColorsLight();
        else
            ImGui.StyleColorsDark();
        var colors = ImGui.GetStyle().Colors;
        colors[(int)ImGuiCol.WindowBg] = _light ? new Vector4(0.95f, 0.96f, 0.98f, 1) : new Vector4(0.07f, 0.085f, 0.12f, 1);
        colors[(int)ImGuiCol.ChildBg] = _light ? Vector4.One : new Vector4(0.1f, 0.12f, 0.165f, 1);
        colors[(int)ImGuiCol.ButtonActive] = new Vector4(0.2f, 0.43f, 0.95f, 1);
        colors[(int)ImGuiCol.Header] = new Vector4(0.25f, 0.49f, 0.96f, 0.28f);
    }
}
