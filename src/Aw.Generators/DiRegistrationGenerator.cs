using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Registration = (string Code, string? Request);

namespace Aw.Generators;

/// <summary>Generates explicit registrations from Aw.Kernel attributes.</summary>
[Generator(LanguageNames.CSharp)]
#pragma warning disable CA1515 // Roslyn instantiates generators through their public parameterless constructor.
public sealed class DiRegistrationGenerator : IIncrementalGenerator
#pragma warning restore CA1515
{
    private const string Markers = "Aw.Kernel.Registration.Aw";
    private const string Commands = "Aw.Sindri.Features.Commands.";
    private const string Extensions = Commands + "SindriCommandServiceCollectionExtensions";
    private const string Di = "global::Microsoft.Extensions.DependencyInjection.";
    private const string Register = Di + "ServiceCollectionServiceExtensions.Add";

    private static readonly DiagnosticDescriptor InvalidType = new(
        "AWG001", "Invalid service class", "measured: {0}, limit: concrete closed class, fix: annotate an accessible non-abstract, non-generic class",
        "Aw.Registration", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor InvalidService = new(
        "AWG002", "Invalid service mapping", "measured: {0}, limit: implemented interfaces with one lifetime, "
            + "fix: use implemented interfaces and the same lifetime, and register Sindri requests through their handler markers",
        "Aw.Registration", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor InvalidValidator = new(
        "AWG003", "Invalid validator", "measured: {0}, limit: concrete IValidator<TRequest>, fix: provide a validator for this request or omit it",
        "Aw.Registration", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor InvalidHandler = new(
        "AWG004", "Invalid Sindri handler", "measured: {0}, limit: one matching IService<TRequest, TResponse> in Sindri Features, "
            + "fix: implement the matching ICommand<TResponse> or IQuery<TResponse> request and use the accessible Sindri registration methods",
        "Aw.Registration", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Keep symbols and syntax trees out of the collected model. Unrelated edits then reuse the emitted source.
        var registrations = Find(context, "Service").Collect()
            .Combine(Find(context, "Command").Collect())
            .Combine(Find(context, "UngatedCommand").Collect())
            .Combine(Find(context, "Query").Collect())
            .Select(static (parts, _) => parts.Left.Left.Left.AddRange(parts.Left.Left.Right).AddRange(parts.Left.Right).AddRange(parts.Right));
        var assembly = context.CompilationProvider.Select(static (compilation, _) => compilation.AssemblyName ?? "Services");
        context.RegisterSourceOutput(assembly.Combine(registrations).WithTrackingName("Registrations"),
            static (output, input) => Emit(output, input.Left, input.Right));
    }

    private static IncrementalValuesProvider<Registration> Find(IncrementalGeneratorInitializationContext context, string kind)
    {
        var candidates = context.SyntaxProvider.ForAttributeWithMetadataName(Markers + kind + "Attribute",
            static (node, _) => node is TypeDeclarationSyntax,
            (match, _) => Analyze(match, kind));
        context.RegisterSourceOutput(candidates, static (output, candidate) =>
        {
            if (candidate.Error is { } error)
            {
                output.ReportDiagnostic(error);
            }
        });
        return candidates.Where(static c => c.Error is null).Select(static (c, _) => c.Entry);
    }

    private static (Registration Entry, Diagnostic? Error) Analyze(GeneratorAttributeSyntaxContext match, string kind)
    {
        var type = (INamedTypeSymbol)match.TargetSymbol;
        var compilation = match.SemanticModel.Compilation;
        string name = Display(type);
        if (!IsConcrete(compilation, type))
        {
            return (default, Diagnostic.Create(InvalidType, match.TargetNode.GetLocation(), name));
        }

        if (kind == "Service")
        {
            // Read every part of a partial class. Distinct at emission collapses repeats across syntax trees.
            var attributes = type.GetAttributes()
                .Where(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, match.Attributes[0].AttributeClass));
            var code = Service(compilation, type, name, attributes);
            return code is null ? (default, Diagnostic.Create(InvalidService, match.TargetNode.GetLocation(), name)) : ((code, null), null);
        }

        var service = compilation.GetTypeByMetadataName("Aw.Kernel.Services.IService`2");
        var contracts = type.AllInterfaces.Where(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, service)).ToArray();
        if (contracts.Length != 1 || !MatchesRequest(compilation, contracts[0], kind))
        {
            return (default, Diagnostic.Create(InvalidHandler, match.TargetNode.GetLocation(), name));
        }

        return Handler(match, kind, contracts[0], name);
    }

    private static (Registration Entry, Diagnostic? Error) Handler(GeneratorAttributeSyntaxContext match, string kind, INamedTypeSymbol contract, string name)
    {
        var compilation = match.SemanticModel.Compilation;
        var request = contract.TypeArguments[0];
        string validator = "global::" + Commands + "AcceptAllValidator<" + Display(request) + ">";
        if (match.Attributes[0].ConstructorArguments.FirstOrDefault().Value is ITypeSymbol custom)
        {
            var expected = compilation.GetTypeByMetadataName("Aw.Kernel.Services.IValidator`1")?.Construct(request);
            if (custom is not INamedTypeSymbol named || !IsConcrete(compilation, named)
                || !named.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, expected)))
            {
                return (default, Diagnostic.Create(InvalidValidator, match.TargetNode.GetLocation(), Display(custom)));
            }

            validator = Display(custom);
        }

        string arguments = Display(request) + ", " + Display(contract.TypeArguments[1]) + ", " + name;
        string code = Register + "Scoped<global::Aw.Kernel.Services.IValidator<" + Display(request) + ">, " + validator + ">(services);\n"
            + "        global::" + Extensions + ".Add" + kind + "<" + arguments + ">(services);";
        return ((code, Display(request)), null);
    }

    private static bool IsConcrete(Compilation compilation, INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Class && !type.IsAbstract && IsClosed(type)
        && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly);

    private static bool IsClosed(INamedTypeSymbol type) =>
        !type.IsUnboundGenericType && !type.IsFileLocal && !type.TypeArguments.Any(static t => t.TypeKind == TypeKind.TypeParameter)
        && (type.ContainingType is null || IsClosed(type.ContainingType));

    private static bool MatchesRequest(Compilation compilation, INamedTypeSymbol contract, string kind)
    {
        var extensions = compilation.GetTypeByMetadataName(Extensions);
        if (extensions is null || !SymbolEqualityComparer.Default.Equals(extensions.ContainingAssembly, compilation.Assembly)
            || !extensions.GetMembers("Add" + kind).OfType<IMethodSymbol>().Any(m => m.IsStatic && m.Arity == 3
                && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)))
        {
            return false;
        }

        string marker = kind == "Query" ? "IQuery" : "ICommand";
        var expected = compilation.GetTypeByMetadataName("Aw.Sindri.Core.Commands." + marker + "`1")?.Construct(contract.TypeArguments[1]);
        return contract.TypeArguments[0].AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, expected));
    }

    // A direct IService mapping would let resolution skip authorization, validation and the command gate.
    private static bool BypassesChain(Compilation compilation, ITypeSymbol service) =>
        service is INamedTypeSymbol named
        && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, compilation.GetTypeByMetadataName("Aw.Kernel.Services.IService`2"))
        && (MatchesRequest(compilation, named, "Command") || MatchesRequest(compilation, named, "Query"));

    private static string? Service(Compilation compilation, INamedTypeSymbol type, string name, IEnumerable<AttributeData> attributes)
    {
        var interfaces = new SortedSet<string>(StringComparer.Ordinal);
        string? lifetime = null;
        foreach (var attribute in attributes)
        {
            var args = attribute.ConstructorArguments;
            string? current = args.FirstOrDefault().Value switch
            {
                0 => "Singleton",
                1 => "Scoped",
                2 => "Transient",
                _ => null,
            };
            if (current is null || (lifetime is not null && lifetime != current))
            {
                return null;
            }

            lifetime = current;
            if (args.Length > 1 && args[1].Value is ITypeSymbol service)
            {
                if (!type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, service)) || BypassesChain(compilation, service))
                {
                    return null;
                }

                interfaces.Add(Display(service));
            }
        }

        string add = Register + lifetime;
        var code = new StringBuilder(add).Append('<').Append(name).Append(">(services);");
        foreach (string service in interfaces)
        {
            code.Append("\n        ").Append(add).Append('<').Append(service).Append(">(services, static sp => ")
                .Append(Di).Append("ServiceProviderServiceExtensions.GetRequiredService<").Append(name).Append(">(sp));");
        }

        return code.ToString();
    }

    private static string Display(ITypeSymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void Emit(SourceProductionContext output, string assembly, ImmutableArray<Registration> registrations)
    {
        string[] parts = assembly.Split('.');
        string suffix = string.Concat(parts.Skip(parts[0] == "Aw" ? 1 : 0));
        if (parts.Any(static part => !SyntaxFacts.IsValidIdentifier(part)))
        {
            assembly = "Aw.Generated";
            suffix = "Services";
        }
        else
        {
            assembly = string.Join(".", parts.Select(static part => SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None ? part : "@" + part));
        }

        var source = new StringBuilder("// <auto-generated/>\nnamespace ").Append(assembly)
            .Append(";\n\ninternal static class GeneratedServiceCollectionExtensions\n{\n    internal static ")
            .Append(Di).Append("IServiceCollection Add").Append(suffix).Append("Generated(this ")
            .Append(Di).Append("IServiceCollection services)\n    {\n");
        AppendRegistrations(output, registrations, source);
        source.Append("        return services;\n    }\n}\n");
        output.AddSource("GeneratedServiceCollectionExtensions.g.cs", source.ToString());
    }

    private static void AppendRegistrations(SourceProductionContext output, ImmutableArray<Registration> registrations, StringBuilder source)
    {
        // A second handler for one request replaces the first chain in DI, potentially skipping the gate.
        var entries = registrations.Distinct().OrderBy(static r => r.Code, StringComparer.Ordinal).ToArray();
        var conflicts = entries.Where(static r => r.Request is not null)
            .GroupBy(static r => r.Request, StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key)
            .ToImmutableHashSet(StringComparer.Ordinal);
        foreach (string? request in conflicts.OrderBy(static name => name, StringComparer.Ordinal))
        {
            output.ReportDiagnostic(Diagnostic.Create(InvalidHandler, Location.None, request));
        }

        foreach (var entry in entries)
        {
            if (entry.Request is null || !conflicts.Contains(entry.Request))
            {
                source.Append("        ").Append(entry.Code).Append('\n');
            }
        }
    }
}
