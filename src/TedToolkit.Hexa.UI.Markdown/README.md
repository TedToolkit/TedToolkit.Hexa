# TedToolkit.Hexa.UI.Markdown

An optional cached Markdown view with syntax highlighting for TedToolkit.Hexa.UI.

Keep one `MarkdownView` on each owning view and call `Draw(text)` inside a
visible ImGui window. The parsed document is reused while the source is
unchanged. Set the content to a new string for streaming updates. The
adapter does not open links or load remote images on behalf of the app.
Parsing, text changes and third-party rendering are outside the UI hot-path
allocation budget. Pass a `MarkdownConfig` to customize ktsu rendering.
