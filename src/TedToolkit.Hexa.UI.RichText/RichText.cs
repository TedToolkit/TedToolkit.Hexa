using System.Globalization;
using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI.RichText;

/// <summary>Run decoration. The host supplies actual bold, italic and code fonts.</summary>
[Flags]
public enum Decoration
{
    /// <summary>Plain text.</summary>
    None = 0,
    /// <summary>Underline.</summary>
    Underline = 1,
    /// <summary>Strike through the center of the text.</summary>
    Strike = 2,
    /// <summary>Native focusable link. Activation reports a run index.</summary>
    Link = 4,
}

/// <summary>A host font and optional colors and decorations for a literal text run.</summary>
public readonly record struct TextRun(string Text, Vector4? Color = null, ImFontPtr Font = default,
    float Size = 0, Decoration Decoration = Decoration.None, Vector4? Background = null);

/// <summary>Draws icons and inline rich text without installing fonts or opening URLs.</summary>
public static class TextExtensions
{
    /// <inheritdoc cref="Icon(Ui,string,ImFontPtr,Vector4?,float)"/>
    public static void Icon(this in WindowScope window, string glyph, ImFontPtr font = default, Vector4? color = null, float size = 0) =>
        window.Content.Icon(glyph, font, color, size);

    /// <inheritdoc cref="IconButton(Ui,int,string,string,ImFontPtr,float,bool)"/>
    public static bool IconButton(this in WindowScope window, int key, string glyph, string tooltip,
        ImFontPtr font = default, float size = 0, bool disabled = false) =>
        window.Content.IconButton(key, glyph, tooltip, font, size, disabled);

    /// <inheritdoc cref="RichText(Ui,ReadOnlySpan{TextRun})"/>
    public static int? RichText(this in WindowScope window, ReadOnlySpan<TextRun> runs) =>
        window.Content.RichText(runs);

    /// <summary>Draws a glyph at a specified unscaled size, inheriting the current size when zero.</summary>
    public static void Icon(this Ui ui, string glyph, ImFontPtr font = default, Vector4? color = null, float size = 0)
    {
        if (!ui.Visible) return;
        using var scope = ImGuiRaii.Font(font, size, enable: !font.IsNull || size > 0);
        ui.Text(glyph, color);
    }

    /// <summary>Submits a native, keyboard-accessible icon button in a stable ID scope.</summary>
    public static bool IconButton(this Ui ui, int key, string glyph, string tooltip,
        ImFontPtr font = default, float size = 0, bool disabled = false)
    {
        if (!ui.Visible) return false;
        using var id = ui.Key(key);
        using var scope = ImGuiRaii.Font(font, size, enable: !font.IsNull || size > 0);
        return ui.Button(glyph).Disabled(disabled).Tooltip(tooltip).Clicked();
    }

    /// <summary>Draws one line and returns the activated link's run index, if any.</summary>
    public static int? RichText(this Ui ui, ReadOnlySpan<TextRun> runs)
    {
        if (!ui.Visible) return null;
        int? clicked = null;
        using var unwrapped = ImGuiRaii.TextWrapPos(-1);
        for (var i = 0; i < runs.Length; i++)
        {
            if (i != 0)
                ImGui.SameLine(0, 0);
            ref readonly var run = ref runs[i];
            using var scope = UseFont(run);
            if (DrawRun(run, i, ImGui.CalcTextSize(run.Text)))
                clicked = i;
        }
        return clicked;
    }

    internal static ImGuiRaii.FontDisposable0 UseFont(in TextRun run) =>
        ImGuiRaii.Font(run.Font, run.Size, enable: !run.Font.IsNull || run.Size > 0);

    internal static bool DrawRun(in TextRun run, int id, Vector2 size)
    {
        var origin = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        if (run.Background is { } background)
            list.AddRectFilled(origin, origin + size, ImGui.GetColorU32(background));

        bool link = (run.Decoration & Decoration.Link) != 0;
        var slot = link ? ImGuiCol.TextLink : ImGuiCol.Text;
        using var color = ImGuiRaii.StyleColor(slot, run.Color.GetValueOrDefault(), enable: run.Color.HasValue);
        bool pressed = false;
        if (link)
        {
            using var key = ImGuiRaii.ID(id);
            pressed = ImGui.TextLink(run.Text);
        }
        else
            ImGui.TextUnformatted(run.Text);

        if (!link && (run.Decoration & Decoration.Underline) != 0)
            Rule(list, origin, size.X, size.Y - 1, ImGui.GetColorU32(slot));
        if ((run.Decoration & Decoration.Strike) != 0)
            Rule(list, origin, size.X, size.Y / 2, ImGui.GetColorU32(slot));
        return pressed;
    }

    private static void Rule(ImDrawListPtr list, Vector2 origin, float width, float y, uint color) =>
        list.AddLine(origin + new Vector2(0, y), origin + new Vector2(width, y), color);
}

/// <summary>Prepared line-breaking opportunities. Construct when content changes and reuse on resize.</summary>
public sealed class RichTextBlock : Component
{
    private readonly record struct Piece(TextRun Run, int Index, bool Space, bool Break);
    private readonly Piece[] _pieces;

    /// <summary>Prepares word boundaries, explicit line breaks and CJK grapheme boundaries.</summary>
    public RichTextBlock(params TextRun[] runs)
    {
        var pieces = new List<Piece>();
        for (var index = 0; index < runs.Length; index++)
        {
            var run = runs[index];
            var text = run.Text;
            var start = 0;
            for (var i = 0; i < text.Length;)
            {
                var length = StringInfo.GetNextTextElementLength(text.AsSpan(i));
                var space = char.IsWhiteSpace(text[i]);
                if (space || IsCjk(text[i]))
                {
                    if (i > start)
                        pieces.Add(new(run with { Text = text[start..i] }, index, false, false));
                    pieces.Add(new(run with { Text = text.Substring(i, length) }, index, space, text[i] is '\n' or '\r'));
                    start = i + length;
                }
                i += length;
            }
            if (start < text.Length)
                pieces.Add(new(run with { Text = text[start..] }, index, false, false));
        }
        _pieces = pieces.ToArray();
    }

    // CJK punctuation, kana, unified ideographs, Hangul syllables and fullwidth characters.
    private static bool IsCjk(char c) => c is >= '\u3000' and <= '\u30ff' or >= '\u3400' and <= '\u9fff'
        or >= '\uac00' and <= '\ud7af' or >= '\uff00' and <= '\uffef';

    /// <summary>Activated source run in the latest draw. The application handles the link.</summary>
    public int? ClickedRun { get; private set; }

    /// <inheritdoc/>
    public override Vector2 Measure(float availableWidth) => Flow(availableWidth, false);

    /// <inheritdoc/>
    public override void Draw(Vector2 size)
    {
        ClickedRun = null;
        using var unwrapped = ImGuiRaii.TextWrapPos(-1);
        Flow(size.X, true);
    }

    private Vector2 Flow(float width, bool draw)
    {
        var origin = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        var offset = Vector2.Zero;
        var height = line;
        var widest = 0f;
        for (var i = 0; i < _pieces.Length; i++)
        {
            ref readonly var piece = ref _pieces[i];
            var run = piece.Run;
            using var font = TextExtensions.UseFont(run);
            var size = ImGui.CalcTextSize(run.Text);
            if (piece.Break || (offset.X > 0 && offset.X + size.X > width))
            {
                offset = new Vector2(0, offset.Y + height);
                height = line;
            }
            if (piece.Break || (piece.Space && offset.X == 0))
                continue;

            if (draw && !piece.Space)
            {
                ImGui.SetCursorScreenPos(origin + offset);
                if (TextExtensions.DrawRun(run, i, size))
                    ClickedRun = piece.Index;
            }
            height = Math.Max(height, size.Y);
            offset.X += size.X;
            widest = Math.Max(widest, offset.X);
        }
        var extent = new Vector2(Math.Min(width, widest), offset.Y + height);
        if (draw)
        {
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(extent);
        }
        return extent;
    }
}
