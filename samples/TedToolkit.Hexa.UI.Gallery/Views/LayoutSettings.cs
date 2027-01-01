namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class LayoutSettings
{
    private const int GapStep = 2;
    private const int MaximumGap = 24;
    private readonly int _defaultGap = (int)Ui.Current.ItemSpacing.X;
    private readonly (int Value, string Text)[] _spacing;
    private int _gap;
    private bool _extra;

    internal LayoutSettings()
    {
        _spacing = [(_defaultGap, "Standard"), (_defaultGap / 2, "Compact"), (_defaultGap * 2, "Spacious")];
        Reset();
    }

    internal int Gap => _gap;
    internal bool ShowExample => _extra;

    internal void Reset()
    {
        _gap = _defaultGap;
        _extra = true;
    }

    internal void Draw()
    {
        Ui.Current.Separator("Layout settings")
            .CheckBox("Show example action").Draw(ref _extra)
            .Select("Spacing", _spacing).Draw(ref _gap)
            .Slider("Gap").Range(0, MaximumGap).Step(GapStep).Draw(ref _gap)
            .Text("Resize the window to see the narrow layout.");
    }
}
