using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace TedToolkit.Hexa.UI.Analyzers;

/// <summary>Prevent a discarded button event chain from silently losing its handlers.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ButtonDrawAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Diagnostic for an incomplete fluent button declaration.</summary>
    public const string Id = "HEXUI001";
    private static readonly DiagnosticDescriptor MissingDraw = new(Id,
        "Finish the button declaration", "Call Draw() to submit the configured button",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [MissingDraw];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var direct = start.Compilation.GetTypeByMetadataName("TedToolkit.Hexa.UI.ButtonBuilder");
            var row = start.Compilation.GetTypeByMetadataName("TedToolkit.Hexa.UI.RowButton");
            if (direct?.ContainingAssembly.Name != "TedToolkit.Hexa.UI" || row is null) return;

            bool IsButton(ITypeSymbol? type) => SymbolEqualityComparer.Default.Equals(type, direct)
                || SymbolEqualityComparer.Default.Equals(type, row);

            start.RegisterOperationAction(operation =>
            {
                var expression = ((IExpressionStatementOperation)operation.Operation).Operation;
                if (expression is ISimpleAssignmentOperation { Target: IDiscardOperation } discard)
                    expression = discard.Value;
                if (expression is not IInvocationOperation last || !IsButton(last.Type)) return;

                // Follow only the receiver. Style extensions can occur after the event.
                for (IInvocationOperation? call = last; call is not null && IsButton(call.Type);)
                {
                    var method = call.TargetMethod;
                    if (method.Name is "OnClick" or "OnRightClick" && IsButton(method.ContainingType))
                    {
                        operation.ReportDiagnostic(Diagnostic.Create(MissingDraw, last.Syntax.GetLocation()));
                        return;
                    }
                    call = (method.IsExtensionMethod && call.Arguments.Length > 0
                        ? call.Arguments[0].Value : call.Instance) as IInvocationOperation;
                }
            }, OperationKind.ExpressionStatement);
        });
    }
}
