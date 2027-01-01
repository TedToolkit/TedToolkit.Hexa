using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using TedToolkit.RoslynHelper;
using TedToolkit.RoslynHelper.Syntaxes;

using static TedToolkit.RoslynHelper.SourceComposer;
using static TedToolkit.RoslynHelper.SourceComposer<TedToolkit.Hexa.UI.Generator.UiActionGenerator>;

namespace TedToolkit.Hexa.UI.Generator;

/// <summary>Generate lazy, per-owner action caches for explicitly annotated methods.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class UiActionGenerator : IIncrementalGenerator
{
    private const string Marker = "TedToolkit.Hexa.UI.UiActionAttribute";
    private static readonly DiagnosticDescriptor Invalid = new(
        "THUI001", "Cannot cache this UI action", "Cannot generate '{0}'. {1}.",
        "Usage", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var actions = context.SyntaxProvider.ForAttributeWithMetadataName(Marker,
            static (node, _) => node is MethodDeclarationSyntax,
            static (ctx, _) => (IMethodSymbol)ctx.TargetSymbol);
        context.RegisterSourceOutput(actions, static (output, method) => Emit(output, method));
    }

    private static void Emit(SourceProductionContext output, IMethodSymbol method)
    {
        var name = CacheName(method);
        var asynchronous = !method.ReturnsVoid;
        var cache = "__" + name;
        var owner = method.ContainingType;
        void Reject(string message) =>
            output.ReportDiagnostic(Diagnostic.Create(Invalid, method.Locations[0], name, message));

        if (method.MethodKind != MethodKind.Ordinary || method.IsGenericMethod ||
            method.Parameters.Length > 1 || method.ReturnsByRef || method.ReturnsByRefReadonly ||
            (asynchronous ? !IsSupportedTask(method) : method.IsAsync) ||
            method.Parameters.Any(static p => p.RefKind != RefKind.None || p.Type.IsRefLikeType ||
                p.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer))
        {
            Reject("Use void with zero or one value, or Task or ValueTask with an optional CancellationToken. Avoid async void and generic methods");
            return;
        }
        if (owner.GetMembers(name).Length > 0 || owner.GetMembers(cache).Length > 0 ||
            owner.GetMembers().OfType<IMethodSymbol>().Any(m => !SymbolEqualityComparer.Default.Equals(m, method) &&
                CacheName(m) == name && m.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == Marker)))
        {
            Reject("The cache name is already in use. Give each annotated method a unique name");
            return;
        }

        TypeDeclaration? outer = null;
        for (var type = owner; type != null; type = type.ContainingType)
        {
            if (type.TypeKind != TypeKind.Class || type.IsFileLocal ||
                type.DeclaringSyntaxReferences.Any(r => r.GetSyntax(output.CancellationToken)
                    is not TypeDeclarationSyntax syntax || !syntax.Modifiers.Any(SyntaxKind.PartialKeyword)))
            {
                Reject("Mark the owner and enclosing classes partial and avoid file-local types");
                return;
            }
            var part = new TypeDeclaration(type.Name,
                type.IsRecord ? TypeDeclarationType.RECORD : TypeDeclarationType.CLASS).Partial;
            part.IsStatic = type.IsStatic;
            foreach (var parameter in type.TypeParameters)
                part.AddTypeParameter(TypeParameter(parameter));
            if (outer != null)
                part.AddMember(outer);
            else
            {
                var field = Field(ActionType(method).Null, cache).Private;
                var property = Property(ActionType(method), name).Private;
                field.IsStatic = property.IsStatic = method.IsStatic;
                IExpression value = method.Name.ToValidIdentifier().ToSimpleName();
                if (asynchronous)
                    value = method.ReturnType.Name == "ValueTask"
                        ? CommandType().Sub("FromValueTask").Invoke(value)
                        : new ObjectCreationExpression(ActionType(method)).AddArgument(value);
                var get = cache.ToSimpleName().CoalesceAssign(value);
                part.AddMember(field).AddMember(property.AddAccessor(
                    new Accessor(AccessorType.GET).AddStatement(get.Return)));
            }
            outer = part;
        }

        var source = File();
        source.NullableContext = NullableContextOptions.Enable;
        source.DisableWarnings = false;
        if (owner.ContainingNamespace.IsGlobalNamespace)
            source.AddMember(outer!);
        else
            source.AddNameSpace(NameSpace(owner.ContainingNamespace.ToDisplayString()).AddMember(outer!));
        var hint = owner.GetDocumentationCommentId()!.Substring(2).Replace('`', '_');
        source.Generate(output, hint + "." + name);
    }

    private static bool IsSupportedTask(IMethodSymbol method) =>
        method.ReturnType.ToDisplayString() is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask" &&
        (method.Parameters.Length == 0 || method.Parameters[0].Type.ToDisplayString() == "System.Threading.CancellationToken");

    private static string CacheName(IMethodSymbol method)
    {
        const string suffix = "Async";
        var name = method.Name;
        if (!method.ReturnsVoid && name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            name = name.Substring(0, name.Length - suffix.Length);
        return name + "Action";
    }

    private static IExpression CommandType() =>
        new AliasExpression("global", "TedToolkit".ToSimpleName()).Sub("Hexa").Sub("UI").Sub("AsyncAction");

    private static DataType ActionType(IMethodSymbol method)
    {
        if (!method.ReturnsVoid)
            return new DataType(CommandType());
        var action = DataType.FromType<Action>();
        return method.Parameters.Length == 0 ? action : action.Generic(DataType.FromSymbol(method.Parameters[0].Type));
    }
}
