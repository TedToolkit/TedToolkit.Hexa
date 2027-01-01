using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI.Styles;

namespace TedToolkit.Hexa.UI.Gallery;

internal sealed class History
{
    private const int Count = 10_000;
    private readonly VariableRowIndex _rows = new(96);
    private readonly List<int> _keys = Enumerable.Range(1, Count).ToList();
    private readonly string[] _text =
    [
        "The assembly is ready. Select a part to review its dimensions.",
        "检查完成。两组螺栓共用同一份网格，选中其中一个实例不会改变其他零件的显示。\n下一步，核对装配体的轴向间隙。",
        "The sleeve is aligned with the housing.\nClearance at the nearest face is 0.42 mm.\nThe reference plane passes through the center of the flange.",
        "Can you show the inspection results in the model tree?",
        "定位到选中的零件后，可以拖动视图检查侧面。按住 Shift 平移，滚动鼠标滚轮缩放。"
    ];
    private readonly string[] _prefixes;
    private int _next, _step;
    private bool _stream = true;
    private double _deadline = 0.5;

    internal History()
    {
        _rows.SetItems(CollectionsMarshal.AsSpan(_keys));
        const string answer = "Checking the selected part…  正在检查装配体。\nThe visible faces belong to the sleeve. The outer rim is clear.\nThe final report includes the reference plane and the measured clearance.";
        int start = answer.IndexOf('\n');
        _prefixes = Enumerable.Range(0, (answer.Length - start + 1) / 2 + 1)
            .Select(i => answer[..Math.Min(answer.Length, start + 2 * i)]).ToArray();
    }

    internal bool Draw()
    {
        using var window = Ui.Window("History").FillViewport().Borderless().Draw();
        using (var bar = window.Row())
        {
            bar.Text("HEXA   /   History").Spacer();
            if (bar.Button("Latest").Primary().Clicked()) _rows.ScrollToEnd();
            if (bar.Button(_stream ? "Pause###play" : "Stream###play").Clicked())
            {
                if (!_stream && _step == _prefixes.Length - 1)
                {
                    _step = 0;
                    _rows.Invalidate(Count);
                }
                _stream = !_stream;
            }
            if (bar.Button("Prepend").Clicked())
            {
                _keys.Insert(0, _next--);
                _rows.SetItems(CollectionsMarshal.AsSpan(_keys));
            }
        }
        if (_stream && ImGui.GetTime() >= _deadline)
        {
            _deadline = ImGui.GetTime() + 0.16;
            _step++;
            _rows.Invalidate(Count);
            if (_step == _prefixes.Length - 1) _stream = false;
        }
        Span<byte> buffer = stackalloc byte[48];
        if (_rows.Count.TryFormat(buffer, out int length, "N0")) window.Text(buffer[..length]);
        window.SameLine().Text("entries     /     Scroll up to pause following");
        using var area = window.Child().Border().Draw();
        foreach (int i in area.VariableRows(_rows, followEnd: true))
        {
            int key = _keys[i];
            bool report = key % 2 == 0;
            area.Text(report ? "Inspection" : "Operator",
                report ? new Vector4(0.32f, 0.82f, 0.76f, 1) : new Vector4(0.55f, 0.70f, 1, 1));
            area.SameLine();
            if (key.TryFormat(buffer, out length)) area.Text(buffer[..length]);
            area.WrappedText(key == Count ? _prefixes[_step] : _text[Math.Abs(key % _text.Length)]);
            area.Separator().Spacing();
        }
        return _stream;
    }
}
