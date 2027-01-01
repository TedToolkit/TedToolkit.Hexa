using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TedToolkit.Hexa.UI.Analyzers;
using TedToolkit.Hexa.UI.CodeFixes;

// Mark expected fixes inline so extra diagnostics and loss of trivia both fail.
const string fixture = """
    using System;
    using TedToolkit.Hexa.UI;

    static class Example
    {
        public static ButtonBuilder Style(this in ButtonBuilder button) => button;
        static void Save() { }
        static void Menu() { }
        static ButtonBuilder Make(Ui ui) => ui.Button("Save").OnClick(Save);
        static void Missing(Ui ui) => ui.Button("Save").OnClick(Save)/*fix*/;
        static void Draw(Ui ui)
        {
            using var window = Ui.Window("Settings").Draw();
            using var child = window.Child().Draw();
            using var row = child.Row();
            window.Button("First").OnClick(Save).OnRightClick(Menu)/*fix*/; // keep
            child.Button("Second")
                .OnRightClick(Menu).Disabled()/*fix*/ /* comment */;
            row.Button("Third").OnRightClick(Menu).OnClick(Save)/*fix*/;
            row.Button("Fourth").OnClick("value", static s => Console.WriteLine(s))/*fix*/;
            _ = ui.Button("Discard").OnClick(Save).Style()/*fix*/;
            Action render = () => Ui.Current.Button("Inline").OnClick(Save)/*fix*/;
            var saved = Make(ui).OnRightClick(Menu);
            saved.Draw();
            window.Button("OK").OnClick(Save).Draw();
            row.Button("Close").OnRightClick(Menu).Draw();
            if (row.Button("Immediate").Clicked()) Menu();
            var held = row.Button("Later").OnClick(Save);
            held.Draw();
            new Other().OnClick(Save);
        }
    }

    sealed class Other
    {
        public Other OnClick(Action action) => this;
    }
    """;
const string marker = "/*fix*/";
using var workspace = new AdhocWorkspace();
var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
var project = workspace.AddProject("Consumer", LanguageNames.CSharp)
    .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
    .WithMetadataReferences(paths.Select(path => MetadataReference.CreateFromFile(path)));
var document = project.AddDocument("Example.cs", fixture.Replace(marker, ""));
var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new ButtonDrawAnalyzer());
var provider = new ButtonDrawCodeFix();
var expected = fixture.Split(marker).Length - 1;
for (var remaining = expected; remaining >= 0; remaining--)
{
    var compilation = await document.Project.GetCompilationAsync() ?? throw new InvalidOperationException();
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length != 0) throw new InvalidOperationException(string.Join("\n", errors.AsEnumerable()));
    var results = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    if (results.Length != remaining || results.Any(d => d.Id != "HEXUI001" || d.Severity != DiagnosticSeverity.Error))
        throw new InvalidOperationException($"Expected {remaining} errors. {string.Join("\n", results)}");
    if (remaining == 0) break;

    var fixes = new List<CodeAction>();
    await provider.RegisterCodeFixesAsync(new CodeFixContext(document, results[0],
        (fix, _) => fixes.Add(fix), CancellationToken.None));
    var operations = await fixes.Single().GetOperationsAsync(CancellationToken.None);
    document = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetDocument(document.Id)!;
}

var actual = (await document.GetTextAsync()).ToString();
if (actual != fixture.Replace(marker, ".Draw()")) throw new InvalidOperationException(actual);
Console.WriteLine($"HEXUI001 fixed {expected} omissions, preserved trivia and recompiled without diagnostics.");

// Match diagnostics by source line as well as ID so unrelated calls stay legal.
const string usage = """
    using System;
    using System.Threading.Tasks;
    using TedToolkit.Hexa.UI;

    class Screen
    {
        static Task SaveAsync() => Task.CompletedTask;
        static ValueTask MenuAsync() => ValueTask.CompletedTask;
        static async void Lost() => await SaveAsync();

        static void Draw(Ui ui)
        {
            using var row = ui.Row();
            ui.Button("A").OnClick(async () => await SaveAsync()).Draw(); // HEXUI002
            row.Button("B").OnRightClick(() => SaveAsync()).Draw(); // HEXUI002
            row.Button("C").OnClick("state", static _ => { MenuAsync(); }).Draw(); // HEXUI002
            ui.Button("D").OnRightClick(Lost).Draw(); // HEXUI002
            row.Button("E").OnClick(() => { _ = SaveAsync(); }).Draw(); // HEXUI002
            ui.CheckBox("Async").OnChange(async _ => await SaveAsync()).Draw(false); // HEXUI002
            ui.CheckBox("Disabled").Disabled(); // HEXUI003
            ui.Child().Border(); // HEXUI003
            ui.Split("side").Stacked(); // HEXUI003
            ui.TreeView("items", new TreeViewState()); // HEXUI003
            row.Slider("Scale").Range(1, 5).Step(1); // HEXUI003
            ui.Button("Save").Disabled(); // HEXUI003
            ui.Button("Style").Primary(); // HEXUI003
            row.Button("Style").Primary(); // HEXUI003
            var held = row.Button("Save");
            held.Tooltip("Changes"); // HEXUI003
            row.CheckBox("Flag").OnChange(static _ => { }); // HEXUI003
            using var grid = ui.Grid(2);
            using (grid.Cell()) ui.Text("Outside"); // HEXUI004
            _ = grid.Cell(); // HEXUI004
            grid.Cell(); // HEXUI004
            grid.Cell().Text("Inside");
            using (var cell = grid.Cell()) cell.Text("Inside");
            held = held.Disabled(false);
            held.Draw();
            var command = new AsyncAction(async () => await SaveAsync());
            ui.Button("Good").OnClick(command).OnRightClick(AsyncAction.FromValueTask(MenuAsync)).Draw();
            row.Button("Sync").OnClick(() => Console.WriteLine("ok")).Draw();
            ui.Button("Nested").OnClick(() => { Func<Task> work = async () => await SaveAsync(); GC.KeepAlive(work); }).Draw();
            new Other().OnClick(async () => await SaveAsync());
        }
    }
    static class Styles
    {
        public static ButtonBuilder Primary(this in ButtonBuilder button) => button;
        public static RowButton Primary(this RowButton button) => button;
    }
    sealed class Other { public void OnClick(Action action) { } }
    """;
// Raw string literals retain checkout line endings. Use Roslyn's line boundaries for both sides.
foreach (var newline in new[] { "\n", "\r\n" })
{
    var sample = project.AddDocument("Usage.cs", usage.ReplaceLineEndings(newline));
    var consumer = await sample.Project.GetCompilationAsync() ?? throw new InvalidOperationException();
    var invalid = consumer.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (invalid.Length != 0) throw new InvalidOperationException(string.Join("\n", invalid.AsEnumerable()));

    var diagnostics = await consumer.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    var expectedUsage = (await sample.GetTextAsync()).Lines
        .Select(line => (Line: line.LineNumber, Id: line.ToString().Split("// ").Last()))
        .Where(x => x.Id.StartsWith("HEXUI", StringComparison.Ordinal)).ToArray();
    var found = diagnostics.OrderBy(d => d.Location.SourceSpan.Start)
        .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line, d.Id));
    if (expectedUsage.Length == 0 || !expectedUsage.SequenceEqual(found) || diagnostics.Any(d => d.Severity != DiagnosticSeverity.Error))
        throw new InvalidOperationException($"Expected {string.Join(", ", expectedUsage)}\n{string.Join("\n", diagnostics)}");
    Console.WriteLine($"HEXUI002-004 matched {expectedUsage.Length} errors with {(newline.Length == 1 ? "LF" : "CRLF")} line endings.");
}
