using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Aw.Generators.Tests;

public sealed class DiRegistrationGeneratorTests
{
    private static readonly ImmutableArray<MetadataReference> _references =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!) // why: set by the .NET host
            .Split(Path.PathSeparator)
            .Where(p => p.Length > 0)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))];

    private static CSharpCompilation Compile(string source) =>
        CSharpCompilation.Create("Aw.Sindri.Features", [CSharpSyntaxTree.ParseText(source)], _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static GeneratorDriver Driver() =>
        CSharpGeneratorDriver.Create([new DiRegistrationGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    [Fact, Trait("Lane", "unit")]
    public void Empty_assembly_emits_a_no_op()
    {
        var driver = Driver().RunGeneratorsAndUpdateCompilation(Compile(""), out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        string text = Assert.Single(driver.GetRunResult().GeneratedTrees).ToString();
        Assert.Contains("AddSindriFeaturesGenerated(", text, StringComparison.Ordinal);
        Assert.Contains("return services;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AddScoped", text, StringComparison.Ordinal);
    }

    private const string Handlers = """
        global using Aw.Kernel.Registration;
        global using Aw.Kernel.Services;
        global using Aw.Sindri.Core.Commands;
        global using Microsoft.Extensions.DependencyInjection;
        namespace Aw.Sindri.Core.Commands
        {
            public interface ICommand<T>;
            public interface IQuery<T>;
        }
        namespace Aw.Sindri.Features.Commands
        {
            internal class AcceptAllValidator<T> : IValidator<T>
            {
                public Aw.Kernel.Result<Aw.Kernel.Unit> Validate(T value) => throw new System.NotImplementedException();
            }
            internal static class SindriCommandServiceCollectionExtensions
            {
                internal static void AddCommand<T, R, S>(IServiceCollection services) where T : ICommand<R> where S : IService<T, R> {}
                internal static void AddUngatedCommand<T, R, S>(IServiceCollection services) where T : ICommand<R> where S : IService<T, R> {}
                internal static void AddQuery<T, R, S>(IServiceCollection services) where T : IQuery<R> where S : IService<T, R> {}
            }
        }
        public abstract class Handler<T> : IService<T, int>
        {
            public System.Threading.Tasks.ValueTask<Aw.Kernel.Result<int>> Handle(T request, System.Threading.CancellationToken token) =>
                throw new System.NotImplementedException();
        }
        public class Write : ICommand<int>;
        public class Change : ICommand<int>;
        public class Read : IQuery<int>;
        """;

    [Fact, Trait("Lane", "unit")]
    public void Emits_all_markers_and_caches_registrations_after_unrelated_edit()
    {
        var compilation = Compile(Handlers + """
            internal class Check : Aw.Sindri.Features.Commands.AcceptAllValidator<Write>;
            [AwCommand(typeof(Check))] class Save : Handler<Write>;
            [AwUngatedCommand] class Move : Handler<Change>;
            [AwQuery] class ListItems : Handler<Read>;
            [AwService(AwServiceLifetime.Singleton)] class @event;
            [AwService(AwServiceLifetime.Transient)] class Item;
            """);
        var driver = Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        string code = Assert.Single(driver.GetRunResult().GeneratedTrees).ToString();
        Assert.Contains(".AddCommand<global::Write, int, global::Save>", code, StringComparison.Ordinal);
        Assert.Contains(".AddUngatedCommand<global::Change, int, global::Move>", code, StringComparison.Ordinal);
        Assert.Contains(".AddQuery<global::Read, int, global::ListItems>", code, StringComparison.Ordinal);
        Assert.Contains("IValidator<global::Write>, global::Check>", code, StringComparison.Ordinal);
        Assert.Contains("global::Aw.Sindri.Features.Commands.AcceptAllValidator<global::Read>", code, StringComparison.Ordinal);
        Assert.Contains(".AddSingleton<global::@event>", code, StringComparison.Ordinal);
        Assert.Contains(".AddTransient<global::Item>", code, StringComparison.Ordinal);
        var changed = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Other;"));
        var result = Assert.Single(driver.RunGenerators(changed).GetRunResult().Results);
        var step = Assert.Single(result.TrackedSteps["Registrations"]);
        Assert.Equal(IncrementalStepRunReason.Cached, Assert.Single(step.Outputs).Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public void Partial_class_forwards_both_ports_to_one_concrete_registration_in_stable_order()
    {
        var first = Compile("""
            using Aw.Kernel.Registration;
            interface IZ;
            interface IA;
            [AwService(AwServiceLifetime.Scoped, typeof(IZ))] partial class Writer : IZ;
            """);
        var second = CSharpSyntaxTree.ParseText("""
            using Aw.Kernel.Registration;
            [AwService(AwServiceLifetime.Scoped, typeof(IA))] partial class Writer : IA;
            """);
        var compilation = first.AddSyntaxTrees(second);
        var driver = Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var errors);
        Assert.Empty(errors);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        string code = Assert.Single(driver.GetRunResult().GeneratedTrees).ToString();
        Assert.Single(code.Split('\n'), line => line.Contains("AddScoped<global::Writer>", StringComparison.Ordinal));
        Assert.Equal(2, code.Split('\n').Count(line => line.Contains("GetRequiredService<global::Writer>(sp)", StringComparison.Ordinal)));
        Assert.True(code.IndexOf("global::IA>", StringComparison.Ordinal) < code.IndexOf("global::IZ>", StringComparison.Ordinal));
        var reordered = compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(compilation.SyntaxTrees.Reverse());
        Assert.Equal(code, Assert.Single(Driver().RunGenerators(reordered).GetRunResult().GeneratedTrees).ToString());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[AwCommand] [AwUngatedCommand] class Both : Handler<Write>;")]
    [InlineData("[AwCommand] class Save : Handler<Write>; [AwUngatedCommand] class Move : Handler<Write>;")]
    public void Conflicting_handlers_cannot_bypass_the_command_gate(string source)
    {
        var result = Driver().RunGenerators(Compile(Handlers + source)).GetRunResult();
        Assert.Equal("AWG004", Assert.Single(result.Diagnostics).Id);
        string code = Assert.Single(result.GeneratedTrees).ToString();
        Assert.DoesNotContain("AddCommand<", code, StringComparison.Ordinal);
        Assert.DoesNotContain("AddUngatedCommand<", code, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[AwService(AwServiceLifetime.Scoped)] abstract class Bad;", "AWG001")]
    [InlineData("[AwService(AwServiceLifetime.Scoped)] class Bad<T>;", "AWG001")]
    [InlineData("[AwService(AwServiceLifetime.Scoped, typeof(System.IDisposable))] class Bad;", "AWG002")]
    [InlineData("[AwService(AwServiceLifetime.Transient, typeof(IService<Write, int>))] class Bad : Handler<Write>;", "AWG002")]
    [InlineData("[AwCommand(typeof(Read))] class Bad : Handler<Write>;", "AWG003")]
    [InlineData("[AwCommand] class Bad;", "AWG004")]
    [InlineData("[AwQuery] class Bad : Handler<Write>;", "AWG004")]
    [InlineData("[AwCommand] class Bad : Handler<Read>;", "AWG004")]
    public void Invalid_annotations_have_actionable_diagnostics(string source, string id)
    {
        var driver = Driver().RunGenerators(Compile(Handlers + source));
        var diagnostic = Assert.Single(driver.GetRunResult().Diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Matches("^measured: .+, limit: .+, fix: .+$", diagnostic.GetMessage());
    }

    [Fact, Trait("Lane", "unit")]
    public void Sibling_assemblies_can_register_IService_directly()
    {
        const string Source = Handlers + "[AwService(AwServiceLifetime.Scoped, typeof(IService<Write, int>))] class Save : Handler<Write>;";
        var compilation = Compile(Source.Replace("SindriCommandServiceCollectionExtensions", "OtherExtensions", StringComparison.Ordinal))
            .WithAssemblyName("Aw.Other.Features");
        var driver = Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        string code = Assert.Single(driver.GetRunResult().GeneratedTrees).ToString();
        Assert.Contains("AddScoped<global::Aw.Kernel.Services.IService<global::Write, int>>", code, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Command_requires_Sindri_extensions()
    {
        const string Source = Handlers + "[AwCommand] class Save : Handler<Write>;";
        Assert.Empty(Driver().RunGenerators(Compile(Source)).GetRunResult().Diagnostics);
        var outside = Compile(Source.Replace("SindriCommandServiceCollectionExtensions", "OtherExtensions", StringComparison.Ordinal))
            .WithAssemblyName("Aw.Other.Features");
        Assert.DoesNotContain(outside.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal("AWG004", Assert.Single(Driver().RunGenerators(outside).GetRunResult().Diagnostics).Id);
    }
}
