using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using TedToolkit.RoslynHelper;
using TedToolkit.RoslynHelper.Syntaxes;

using static TedToolkit.RoslynHelper.SourceComposer;
using static TedToolkit.RoslynHelper.SourceComposer<TedToolkit.Hexa.UI.Generator.UiActionGenerator>;

namespace TedToolkit.Hexa.UI.Generator;

/// <summary>Generate lazy, per-owner delegates for explicitly annotated methods.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class UiActionGenerator : IIncrementalGenerator
{
    private const string Marker = "TedToolkit.Hexa.UI.UiActionAttribute";
    private static readonly DiagnosticDescriptor Invalid = new(
        "THUI001", "Cannot cache this UI action", "Cannot generate '{0}Action'. {1}.",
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
        var name = method.Name + "Action";
        var cache = "__" + name;
        var owner = method.ContainingType;
        void Reject(string message) =>
            output.ReportDiagnostic(Diagnostic.Create(Invalid, method.Locations[0], method.Name, message));

        if (method.MethodKind != MethodKind.Ordinary || !method.ReturnsVoid || method.IsGenericMethod ||
            method.IsAsync || method.Parameters.Length > 1 ||
            method.Parameters.Any(static p => p.RefKind != RefKind.None || p.Type.IsRefLikeType ||
                p.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer))
        {
            Reject("Use a synchronous, non-generic void method with zero or one by-value parameter");
            return;
        }
        if (owner.GetMembers(name).Length > 0 || owner.GetMembers(cache).Length > 0 ||
            owner.GetMembers(method.Name).OfType<IMethodSymbol>().Count(m =>
                m.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == Marker)) > 1)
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
                var get = cache.ToSimpleName().CoalesceAssign(method.Name.ToValidIdentifier().ToSimpleName());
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

    private static DataType ActionType(IMethodSymbol method)
    {
        var action = DataType.FromType<Action>();
        return method.Parameters.Length == 0 ? action : action.Generic(DataType.FromSymbol(method.Parameters[0].Type));
    }
}
