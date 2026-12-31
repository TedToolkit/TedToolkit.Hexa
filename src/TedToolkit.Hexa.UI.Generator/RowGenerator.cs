using System.Collections.Immutable;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TedToolkit.Hexa.UI.Generator;

/// <summary>Supply known caption widths to a row without rewriting button calls or action bodies.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class RowGenerator : IIncrementalGenerator
{
    private const string Ui = "TedToolkit.Hexa.UI.";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var plans = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Spacer" },
                ArgumentList.Arguments.Count: 0
            },
            static (syntax, token) => Analyze(syntax, token))
            .Where(static plan => plan != null);
        context.RegisterSourceOutput(plans.Collect(), static (output, rows) => Emit(output, rows));
    }

    private static Plan? Analyze(GeneratorSyntaxContext syntax, CancellationToken token)
    {
        var call = (InvocationExpressionSyntax)syntax.Node;
        var model = syntax.SemanticModel;
        if (call.Parent is not ExpressionStatementSyntax { Parent: BlockSyntax block } statement ||
            call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver } ||
            model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol method ||
            method.ContainingAssembly.Name != "TedToolkit.Hexa.UI" ||
            method.ContainingType.ToDisplayString() is not (Ui + "DeferredRow" or Ui + "Layout"))
            return null;

        var row = model.GetSymbolInfo(receiver, token).Symbol;
        if (row is not (ILocalSymbol or IParameterSymbol)) return null;
        var labels = ImmutableArray.CreateBuilder<string>();
        for (var i = block.Statements.IndexOf(statement) + 1; i < block.Statements.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var candidate = block.Statements[i];
            if (candidate is not IfStatementSyntax { Condition: InvocationExpressionSyntax condition } action ||
                Caption(model, row, condition, token) is not { Length: > 0 } label)
            {
                // A mixed fixed and dynamic run must keep its runtime behavior.
                if (UsesRow(candidate, row)) return null;
                break;
            }
            // Never infer through a handler that may add other items to this row.
            if (UsesRow(action.Statement, row) || action.Else != null)
                return null;
            labels.Add(label);
        }
        if (labels.Count < 2) return null;

#pragma warning disable RSEXPERIMENTAL002
        var location = model.GetInterceptableLocation(call, token);
        return location == null ? null :
            new Plan(method.ContainingType.Name, location.Version, location.Data, labels.ToImmutable());
#pragma warning restore RSEXPERIMENTAL002
    }

    private static bool UsesRow(SyntaxNode statement, ISymbol row) =>
        statement.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Any(id => id.Identifier.ValueText == row.Name);

    private static string? Caption(SemanticModel model, ISymbol row, InvocationExpressionSyntax call, CancellationToken token)
    {
        if (call.Expression is not MemberAccessExpressionSyntax
            { Name.Identifier.ValueText: "Clicked", Expression: InvocationExpressionSyntax chain } ||
            model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol clicked ||
            clicked.ContainingType.ToDisplayString() != Ui + "LayoutInteraction")
            return null;

        while (chain.Expression is MemberAccessExpressionSyntax member)
        {
            if (model.GetSymbolInfo(chain, token).Symbol is not IMethodSymbol method) return null;
            if (member.Expression is IdentifierNameSyntax target && method.Name == "Button" &&
                method.ContainingType.ToDisplayString() is Ui + "DeferredRow" or Ui + "Layout" &&
                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(target, token).Symbol, row) &&
                chain.ArgumentList.Arguments.Count == 1)
            {
                var argument = chain.ArgumentList.Arguments[0].Expression;
                return model.GetConstantValue(argument, token) is { HasValue: true, Value: string text } ? text : null;
            }
            if (member.Expression is not InvocationExpressionSyntax inner ||
                method.ContainingType.ToDisplayString() is not (Ui + "RowButton" or Ui + "Styles.SemanticColors"))
                break;
            chain = inner;
        }
        return null;
    }

    private sealed class Plan(string type, int version, string data, ImmutableArray<string> labels)
    {
        internal readonly string Type = type;
        internal readonly int Version = version;
        internal readonly string Data = data;
        internal readonly ImmutableArray<string> Labels = labels;
    }

    private static void Emit(SourceProductionContext output, ImmutableArray<Plan?> plans)
    {
        if (plans.IsDefaultOrEmpty) return;
        var source = new StringBuilder("""
            // <auto-generated/>
            #nullable enable
            namespace System.Runtime.CompilerServices
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Method)]
                file sealed class InterceptsLocationAttribute : global::System.Attribute
                {
                    public InterceptsLocationAttribute(int version, string data) { }
                }
            }
            namespace TedToolkit.Hexa.UI.Generated
            {
                file static class Rows
                {
            """);
        source.AppendLine();
        for (var i = 0; i < plans.Length; i++)
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            var plan = plans[i]!;
            var captions = string.Join(", ", plan.Labels.Skip(1).Select(static value => SymbolDisplay.FormatLiteral(value, true)));
            source.AppendLine($$"""
                        private static readonly string[] Labels{{i}} = { {{captions}} };
                        [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{plan.Version}}, {{SymbolDisplay.FormatLiteral(plan.Data, true)}})]
                        internal static void Space{{i}}(this in global::TedToolkit.Hexa.UI.{{plan.Type}} row, int weight)
                            => global::TedToolkit.Hexa.UI.RowMeasurement.Spacer(row, weight, Labels{{i}});
                """);
        }
        source.AppendLine("    }").AppendLine("}");
        output.AddSource("Hexa.Rows.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }
}
