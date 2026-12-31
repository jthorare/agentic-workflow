using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aw.Analyzers;

/// <summary>AW1012 only recognizes fixed answers. A double that exercises behavior belongs in its test.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class DuplicateTestFakeAnalyzer : DiagnosticAnalyzer
{
    private const string Profile = "Aw.Sindri.Core.Profile.IApprovedProfile";
    private const string Caller = "Aw.Sindri.Core.Commands.ICallerContextAccessor";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [AwDiagnostics.DuplicateTestFake];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext start)
    {
        if (start.Compilation.AssemblyName?.EndsWith(".Tests", StringComparison.Ordinal) != true)
        {
            return;
        }

        var profile = start.Compilation.GetTypeByMetadataName(Profile);
        var caller = start.Compilation.GetTypeByMetadataName(Caller);
        if (profile is null && caller is null)
        {
            return;
        }

        var legacy = start.Options.AdditionalFiles
            .FirstOrDefault(file => string.Equals(Path.GetFileName(file.Path), "DuplicateTestFakes.txt", StringComparison.Ordinal))
            ?.GetText(start.CancellationToken)?.Lines.Select(line => line.ToString()).ToImmutableHashSet(StringComparer.Ordinal);
        start.RegisterSymbolAction(c => Check(c, profile, caller, legacy), SymbolKind.NamedType);
    }

    private static void Check(SymbolAnalysisContext context, INamedTypeSymbol? profile, INamedTypeSymbol? caller, ImmutableHashSet<string>? legacy)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || type.DeclaredAccessibility is not (Accessibility.Private or Accessibility.Internal))
        {
            return;
        }

        var replacement = Replacement(type, profile, caller);
        if (replacement is not null && legacy?.Contains(type.ToDisplayString()) != true && IsFixed(type, context.CancellationToken))
        {
            context.ReportDiagnostic(Diagnostic.Create(AwDiagnostics.DuplicateTestFake, type.Locations[0], type.ToDisplayString(), replacement));
        }
    }

    private static string? Replacement(INamedTypeSymbol type, INamedTypeSymbol? profile, INamedTypeSymbol? caller) =>
        profile is not null && type.Interfaces.Contains(profile, SymbolEqualityComparer.Default) ? "InMemoryProfiles"
            : caller is not null && type.Interfaces.Contains(caller, SymbolEqualityComparer.Default) ? "FixedCallerContextAccessor" : null;

    private static bool IsFixed(INamedTypeSymbol type, CancellationToken token)
    {
        if (type.DeclaringSyntaxReferences.Length != 1 || type.DeclaringSyntaxReferences[0].GetSyntax(token) is not TypeDeclarationSyntax declaration
            || type.InstanceConstructors.SelectMany(c => c.Parameters).Any(p => Behavioral(p.Type)))
        {
            return false;
        }

        return declaration.Members.Count > 0 && !type.GetMembers().Any(HasBehavior) && declaration.Members.All(FixedMember);
    }

    private static bool HasBehavior(ISymbol member) => member switch
    {
        IFieldSymbol { IsImplicitlyDeclared: false } field => (!field.IsReadOnly && !field.IsConst) || Behavioral(field.Type),
        IPropertySymbol { SetMethod: not null } => true,
        _ => false,
    };

    private static bool FixedMember(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field => !field.DescendantNodes().Any(n => n is ThrowExpressionSyntax or AnonymousFunctionExpressionSyntax),
        MethodDeclarationSyntax method => FixedAnswer(method.ExpressionBody, method.Body),
        PropertyDeclarationSyntax property => property.ExpressionBody is { } body ? Constant(body.Expression)
            : FixedGetter(property),
        _ => false,
    };

    private static bool FixedGetter(PropertyDeclarationSyntax property)
    {
        if (property.AccessorList?.Accessors.Count != 1)
        {
            return false;
        }

        var getter = property.AccessorList.Accessors[0];
        return getter.Body is null && getter.ExpressionBody is null
            ? property.Initializer is null || Constant(property.Initializer.Value)
            : FixedAnswer(getter.ExpressionBody, getter.Body);
    }

    private static bool Behavioral(ITypeSymbol type) =>
        type.TypeKind == TypeKind.Delegate || Same(type.ToDisplayString(), Profile) || Same(type.ToDisplayString(), Caller);

    private static bool FixedAnswer(ArrowExpressionClauseSyntax? arrow, BlockSyntax? block) =>
        arrow is not null ? Constant(arrow.Expression)
            : block?.Statements.Count == 1 && block.Statements[0] is ReturnStatementSyntax { Expression: { } expression } && Constant(expression);

    private static bool Constant(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax or DefaultExpressionSyntax or IdentifierNameSyntax => true,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } => true,
        CastExpressionSyntax cast => Constant(cast.Expression),
        ParenthesizedExpressionSyntax wrapped => Constant(wrapped.Expression),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } invocation =>
            FixedFactory(call) && FixedArguments(invocation.ArgumentList),
        ObjectCreationExpressionSyntax creation => FixedCreation(creation),
        ImplicitObjectCreationExpressionSyntax creation => FixedArguments(creation.ArgumentList),
        _ => false,
    };

    private static bool FixedCreation(ObjectCreationExpressionSyntax creation) =>
        (Same(creation.Type.ToString(), "LoadedProfile") || Same(creation.Type.ToString(), "string"))
        && creation.ArgumentList is { } list && FixedArguments(list);

    private static bool FixedFactory(MemberAccessExpressionSyntax call) =>
        Factory(call, "ValueTask", "FromResult") || Factory(call, "Results", "Success") || Factory(call, "ProfileHash", "From");

    private static bool Factory(MemberAccessExpressionSyntax call, string type, string name) =>
        Same(call.Expression.ToString(), type) && Same(call.Name.Identifier.ValueText, name);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);

    private static bool FixedArguments(ArgumentListSyntax arguments) => arguments.Arguments.All(a => Constant(a.Expression));
}
