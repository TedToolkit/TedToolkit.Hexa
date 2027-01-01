using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace TedToolkit.Hexa.UI.Analyzers;

/// <summary>Check event handlers, Fluent results and layout cell ownership.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ButtonDrawAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Diagnostic for an incomplete fluent button declaration.</summary>
    public const string Id = "HEXUI001";
    private static readonly DiagnosticDescriptor MissingDraw = new(Id,
        "Finish the button declaration", "Call Draw() to submit the configured button",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor AsyncVoid = new("HEXUI002",
        "Keep asynchronous work observable",
        "Use a cached AsyncAction for asynchronous work and synchronous handlers for editor changes",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor Unused = new("HEXUI003",
        "Keep the Fluent result", "Keep the result of {0} or finish the chain with Draw",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor Cell = new("HEXUI004",
        "Use the returned layout cell", "Draw through the returned cell or pass it to a layout function",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [MissingDraw, AsyncVoid, Unused, Cell];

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

            var layout = start.Compilation.GetTypeByMetadataName("TedToolkit.Hexa.UI.Layout");
            var task = start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
            var valueTask = start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask");
            var genericValueTask = start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1");

            bool IsTask(ITypeSymbol? type)
            {
                if (type is null) return false;
                var comparer = SymbolEqualityComparer.Default;
                return comparer.Equals(type, task) || comparer.Equals(type.BaseType, task) ||
                    comparer.Equals(type, valueTask) || comparer.Equals(type.OriginalDefinition, genericValueTask);
            }

            bool UnsafeHandler(IOperation value)
            {
                if (value is IConversionOperation conversion) return UnsafeHandler(conversion.Operand);
                if (value is IDelegateCreationOperation creation) return UnsafeHandler(creation.Target);
                if (value is IMethodReferenceOperation method) return method.Method.IsAsync && method.Method.ReturnsVoid;
                if (value is not IAnonymousFunctionOperation lambda) return false;
                return lambda.Symbol.IsAsync || DropsTask(lambda.Body);
            }

            bool DropsTask(IOperation node)
            {
                if (node is IAnonymousFunctionOperation or ILocalFunctionOperation) return false;
                if (node is IExpressionStatementOperation statement)
                {
                    var expr = statement.Operation;
                    if (expr is ISimpleAssignmentOperation { Target: IDiscardOperation } discard)
                        expr = discard.Value;
                    if (IsTask(expr.Type) || expr is IConditionalAccessOperation access && IsTask(access.WhenNotNull.Type))
                        return true;
                }
                foreach (var child in node.ChildOperations)
                    if (DropsTask(child)) return true;
                return false;
            }

            start.RegisterOperationAction(operation =>
            {
                var call = (IInvocationOperation)operation.Operation;
                var method = call.TargetMethod;
                if ((method.Name is "OnClick" or "OnRightClick" && IsButton(method.ContainingType)) ||
                    (method.Name == "OnChange" && SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, direct.ContainingAssembly)))
                {
                    foreach (var argument in call.Arguments)
                        if (argument.Parameter?.Type.TypeKind == TypeKind.Delegate && UnsafeHandler(argument.Value))
                            operation.ReportDiagnostic(Diagnostic.Create(AsyncVoid, argument.Syntax.GetLocation()));
                }
                if (method.Name == "Cell" && SymbolEqualityComparer.Default.Equals(method.ContainingType, layout) &&
                    call.Parent is IUsingOperation or IExpressionStatementOperation or ISimpleAssignmentOperation { Target: IDiscardOperation })
                    operation.ReportDiagnostic(Diagnostic.Create(Cell, call.Syntax.GetLocation()));
            }, OperationKind.Invocation);

            start.RegisterOperationAction(operation =>
            {
                var expression = ((IExpressionStatementOperation)operation.Operation).Operation;
                if (expression is ISimpleAssignmentOperation { Target: IDiscardOperation } discard)
                    expression = discard.Value;
                if (expression is not IInvocationOperation last) return;
                var method = last.TargetMethod;
                if (!IsButton(last.Type))
                {
                    // Layout options mutate a shared lease. Immutable options need their return value.
                    if (last.Type is { } type && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, direct.ContainingAssembly)
                        && type.Name is "Change" or "WindowBuilder" or "ChildBuilder" or "SplitBuilder" or "CheckBoxBuilder" or
                            "TreeViewBuilder" or "TextInputBuilder" or "RangedSlider" or "LayoutCheck" or "LayoutTextInput" or "LayoutRange")
                        operation.ReportDiagnostic(Diagnostic.Create(Unused, last.Syntax.GetLocation(), method.Name));
                    return;
                }

                // Follow only the receiver. Style extensions can occur after the event.
                for (IInvocationOperation? call = last; call is not null && IsButton(call.Type);)
                {
                    var current = call.TargetMethod;
                    if (current.Name is "OnClick" or "OnRightClick" && IsButton(current.ContainingType))
                    {
                        operation.ReportDiagnostic(Diagnostic.Create(MissingDraw, last.Syntax.GetLocation()));
                        return;
                    }
                    call = (current.IsExtensionMethod && call.Arguments.Length > 0
                        ? call.Arguments[0].Value : call.Instance) as IInvocationOperation;
                }
                if (IsButton(method.ContainingType) || method.IsExtensionMethod ||
                    SymbolEqualityComparer.Default.Equals(last.Type, direct))
                    operation.ReportDiagnostic(Diagnostic.Create(Unused, last.Syntax.GetLocation(), method.Name));
            }, OperationKind.ExpressionStatement);
        });
    }
}
