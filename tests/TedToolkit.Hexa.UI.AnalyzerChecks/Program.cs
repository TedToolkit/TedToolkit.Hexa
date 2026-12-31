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
