using System.Collections.Immutable;
using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace TedToolkit.Hexa.UI.CodeFixes;

/// <summary>Finish a discarded button while preserving comments and formatting.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ButtonDrawCodeFix)), Shared]
public sealed class ButtonDrawCodeFix : CodeFixProvider
{
    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds => ["HEXUI001"];

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(context.Span, getInnermostNodeForTie: true) is not InvocationExpressionSyntax call) return;
        context.RegisterCodeFix(CodeAction.Create("Append .Draw()", _ =>
        {
            var draw = InvocationExpression(MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                call.WithoutTrivia(), IdentifierName("Draw"))).WithTriviaFrom(call);
            return Task.FromResult(document.WithSyntaxRoot(root.ReplaceNode(call, draw)));
        }, nameof(ButtonDrawCodeFix)), context.Diagnostics);
    }
}
