using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI.Motion;
using TedToolkit.Hexa.UI.RichText;
using TedToolkit.Hexa.UI.Styles;
using TedToolkit.Hexa.UI.Themes;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed partial class LayoutGallery(bool styled, bool controls, bool functions)
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PinDuration = TimeSpan.FromMilliseconds(180);
    private AnimatedFloat _pinProgress;
    private readonly RichTextBlock _help = new(
        new TextRun("Workspace   ", Decoration: Decoration.Underline),
        new TextRun("Choose a device, filter the tags or "),
        new TextRun("restore defaults", Decoration: Decoration.Link),
        new TextRun("."));
    private static readonly string[] Tags = ["Design", "Build", "Review", "Test", "Release", "Documentation", "Automation"];
    private readonly Devices _devices = new(styled);
    private readonly DatePicker _calendar = new();
    private readonly Toast _notice = new("##notice");
    private readonly TextRun[] _caption = [new("Selected   "), new(Tags[0])];
    private DateOnly _date = DateOnly.FromDateTime(DateTime.Today);
    private Vector4 _color = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
    private bool _pinned;
    private int _selected;

    internal bool Animating { get; private set; }

    internal void Reset()
    {
        _date = DateOnly.FromDateTime(DateTime.Today);
        _color = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
        _pinned = false;
        _selected = 0;
        _devices.Reset();
        ResetFunctions();
    }

    internal void Draw()
    {
        var ui = new Ui();
        using (var tabs = ui.Tabs("Showcase"))
        {
            if (tabs)
            {
                using (var tab = ui.Tab("Composition"))
                {
                    if (tab)
                        Composition();
                }
                using (var tab = ui.Tab("Functions", select: functions))
                {
                    functions = false;
                    if (tab)
                        DrawFunctions(ui);
                }
                using (var tab = ui.Tab("Controls", select: controls))
                {
                    controls = false;
                    if (tab)
                        Controls();
                }
            }
        }
        Animating = _notice.Draw() || _pinProgress.Running;
    }

    private void Composition()
    {
        var ui = new Ui();
        ImGui.SeparatorText("Grid   /   Nested components");
        ui.Draw(_devices);

        ImGui.SeparatorText("Wrap   /   Natural button widths");
        Layout tags;
        RowButton open, pin;
        using (var tools = ui.Vertical())
        {
            tags = tools.Wrap();
            for (var i = 0; i < Tags.Length; i++)
            {
                var tag = tags.Button(Tags[i]);
                if (styled && i == _selected)
                    tag.Primary();
            }
            using var stack = tools.Stack();
            const int ProjectWidthEm = 18;
            open = stack.Button("Project details", minWidth: ImGui.GetFontSize() * ProjectWidthEm);
            pin = stack.Button(_pinned ? "Unpin###pin" : "Pin###pin", anchor: Anchor.TopRight);
            if (styled)
                pin.Primary();
        }
        _selected = tags.ClickedIndex ?? _selected;
        _caption[1] = new(Tags[_selected]);
        ui.RichText(_caption);
        if (pin.Clicked())
            _pinned = !_pinned;
        if (open.Clicked())
            _notice.Show("Opened project", NoticeDuration);
        var amount = _pinProgress.MoveTo(_pinned ? 1 : 0, PinDuration);
        if (amount > 0)
            ImGui.ProgressBar(amount, new Vector2(-1, ImGui.GetTextLineHeight()), "Pinned");

        ImGui.SeparatorText("Grid   /   Weighted tracks and spans");
        RowButton left, right, save, discard;
        using (var tracks = ui.GridColumns([1, 2, 1]))
        {
            left = tracks.Button("Back");
            tracks.Text(Tags[_selected]);
            right = tracks.Button("Next");
            save = tracks.Button("Save workspace", span: 2);
            discard = tracks.Button("Discard");
            if (styled)
            {
                save.Primary();
                discard.Danger();
            }
        }
        if (left.Clicked())
            _selected = (_selected + Tags.Length - 1) % Tags.Length;
        if (right.Clicked())
            _selected = (_selected + 1) % Tags.Length;
        if (save.Clicked())
            _notice.Show("Saved locally", NoticeDuration);
        if (discard.Clicked())
            Reset();
        using (var help = ui.Vertical())
            help.Add(_help);
        if (_help.ClickedRun.HasValue)
            Reset();
    }

    private void Controls()
    {
        var ui = new Ui();
        _calendar.Changed("Due date", ref _date);
        ui.ColorPicker("Accent").Changed(ref _color);
        ui.Icon("*", color: _color);
        ImGui.SameLine();
        if (ui.Button("Actions").Clicked())
            ui.OpenPopup("Actions menu");
        var confirm = false;
        using (var popup = ui.Popup("Actions menu"))
        {
            if (popup)
            {
                using var menu = ui.Menu("Project");
                if (menu)
                {
                    if (ui.MenuItem("Save"))
                        _notice.Show("Saved locally", NoticeDuration);
                    confirm = ui.MenuItem("Reset");
                }
            }
        }
        if (confirm)
            ui.OpenPopup("Reset project?");
        using (var modal = ui.Dialog("Reset project?"))
        {
            if (modal)
            {
                ui.Text("Restore the original values?");
                if (ui.Button("Confirm").Clicked())
                {
                    Reset();
                    ui.ClosePopup();
                }
                ImGui.SameLine();
                if (ui.Button("Cancel").Clicked())
                    ui.ClosePopup();
            }
        }
        ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        using var tree = ui.Tree("Devices");
        if (!tree)
            return;
        using var table = ui.Table("Status", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg);
        if (table)
            _devices.DrawStatus();
    }

    private sealed class Devices(bool styled) : LayoutComponent
    {
        private const int CardWidthEm = 15;
        private readonly ProjectCard[] _cards = [
            new("Network", "Latency", styled),
            new("Display", "Resolution", styled),
            new("Sound", "Output", styled)
        ];

        public override void Compose(Layout content)
        {
            var grid = content.Grid(minWidth: ImGui.GetFontSize() * CardWidthEm);
            foreach (var card in _cards)
                grid.Add(card);
        }

        internal void Reset()
        {
            foreach (var card in _cards)
                card.Reset();
        }

        internal void DrawStatus()
        {
            foreach (var card in _cards)
                card.DrawStatus();
        }
    }

    private sealed class ProjectCard(string name, string detail, bool styled) : LayoutComponent
    {
        private readonly UiState<bool> _enabled = new(true);

        internal void Reset() => _enabled.Value = true;

        public override void Compose(Layout content)
        {
            if (styled)
                content.AsCard();
            content.Text(name);
            content.CheckBox(detail, _enabled);
        }

        internal void DrawStatus()
        {
            var ui = new Ui();
            ui.Cell();
            ui.Text(name);
            ui.Cell();
            ui.Text(_enabled.Value ? "Enabled" : "Disabled");
        }
    }
}
