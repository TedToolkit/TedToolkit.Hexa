# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

public sealed class SearchBox
{
    private string _query = "";

    public bool Draw()
    {
        var ui = new Ui();
        var row = ui.Row();
        var query = row.Edit(ui.TextInput("##query").Placeholder("Filter"), _query);
        var find = row.Button("Find");
        row.Draw();
        _query = query.Value;
        return query.Submitted || find.Clicked;
    }

    public string Query => _query;
}
```

Keep the view between frames. Call Draw in a visible window and give repeated
views distinct ImGui IDs. Read handles after the root
draws and within the same frame. Rows and nested layouts reuse lists on the
rendering thread. First use and capacity growth can allocate. Call
`LayoutStorage.Release()` when shutting down your host. Text edits can allocate
a new string.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Grid, Wrap and Stack](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/composition.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
