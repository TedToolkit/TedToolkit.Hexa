# TedToolkit.Hexa.UI.RichText

Cached inline text, wrapped paragraphs, links and host font icons for TedToolkit.Hexa.UI.

Use `using TedToolkit.Hexa.UI.RichText;` for `ui.Icon`, `ui.IconButton` and
`ui.RichText`. Keep text runs on your view. A `RichTextBlock` prepares
fragments once and can be added to Grid, Wrap, Column or Stack as a component.
Read its clicked link after root submission. Links report a run index and
never launch a browser. The host supplies fonts and glyph coverage.

```csharp
private readonly RichTextBlock _help = new(
    new TextRun("Workspace  ", Decoration: Decoration.Underline),
    new TextRun("Restore defaults", Decoration: Decoration.Link));

public void Draw()
{
    using (var body = Ui.Current.Column().Draw())
        body.Add(1, _help);
    if (_help.ClickedRun == 1)
        Reset();
}
```

Prepare a new block when the text or formatting changes. Resizing reuses
the prepared text. The block breaks at whitespace, explicit newlines and
common CJK grapheme boundaries. It does not implement all Unicode line
breaking rules. Long unbroken words may clip. Supply fonts for bold,
italic, code or icons. Markdown parsing lives in the separate Markdown adapter.
