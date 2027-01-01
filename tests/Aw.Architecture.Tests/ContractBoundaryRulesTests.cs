using System.Reflection;
using Aw.Architecture.Tests.Fixtures;
using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-CONTRACT-001 over the real contract and project files, and each part proven on a fixture that breaks it.</summary>
[Trait("Lane", "integration")]
public sealed class ContractBoundaryRulesTests
{
    private const string Contract = "Aw.Sindri.Contracts";
    private const string Bad = "Aw.Architecture.Tests.Fixtures.ContractBad";

    private static readonly string[] _roots = ["src", "tests"];

    private static Assembly ContractAssembly => Production.Assemblies.Single(static a => a.GetName().Name == Contract);

    [Fact]
    public void The_contract_uses_no_io_no_http_and_no_server_type()
    {
        Assert.Contains(Production.Edges, static e => TypeNames.Qualified(e.Origin).StartsWith(Contract + ".", StringComparison.Ordinal));

        Verify.None(ContractBoundaryRules.CheckUses(Production.Edges, Contract)
            .Concat(ContractBoundaryRules.CheckReferences(ContractAssembly.GetReferencedAssemblies().Select(static a => a.Name!))));
    }

    [Fact]
    public void The_contract_hides_secrets_and_reads_unknown_fields() =>
        Verify.None(ContractBoundaryRules.CheckSecrets(ContractAssembly.GetTypes()).Concat(ContractBoundaryRules.CheckUnknownFields(ContractAssembly.GetTypes())));

    [Fact]
    public void No_project_compiles_the_source_of_another()
    {
        var projects = _roots
            .SelectMany(static d => Directory.EnumerateFiles(Path.Combine(Solution.RepoRoot, d), "*.csproj", SearchOption.AllDirectories))
            .Select(static p => (Path.GetRelativePath(Solution.RepoRoot, p).Replace('\\', '/'), File.ReadAllText(p)))
            .ToList();
        Assert.Contains(projects, static p => p.Item1 == "src/Sindri/Aw.Sindri.Host/Aw.Sindri.Host.csproj");

        Verify.None(ContractBoundaryRules.CheckCompileItems(projects));
    }

    [Fact]
    public void Io_http_and_server_types_in_a_contract_are_reported() =>
        Verify.Exactly(ContractBoundaryRules.CheckUses(FixtureSet.Edges("ContractBad"), Bad), ContractBoundaryRules.Id,
            "LeakyContract uses System.IO.File",
            "LeakyContract uses System.Net.Http.HttpClient",
            "LeakyContract uses System.Net.Dns",
            "LeakyContract uses System.Console",
            "LeakyContract uses Aw.Sindri.Features.");

    [Theory]
    [InlineData("Aw.Kernel.Data")]
    [InlineData("Aw.Sindri.Core")]
    [InlineData("Microsoft.AspNetCore.Http")]
    [InlineData("Temporalio")]
    public void A_reference_past_the_kernel_and_vogen_is_reported(string name) =>
        Verify.Exactly(ContractBoundaryRules.CheckReferences(["System.Runtime", "Aw.Kernel", "Vogen.SharedTypes", name]), ContractBoundaryRules.Id, $"references {name}");

    [Fact]
    public void A_printed_secret_is_reported_also_when_ToString_is_written_by_hand() =>
        Verify.Exactly(ContractBoundaryRules.CheckSecrets(Of("ContractBad")), ContractBoundaryRules.Id,
            ".PrintedSecret.DeviceToken is not", "HandPrintedSecret.PairCode is not", "PrintedUriSecret.TokenUrl is not", "ThrowingSecret.TokenUrl is not");

    [Fact]
    public void A_type_or_a_context_that_refuses_unknown_fields_is_reported() =>
        Verify.Exactly(ContractBoundaryRules.CheckUnknownFields(Of("ContractBad")), ContractBoundaryRules.Id,
            "ClosedAnswer refuses", "ClosedContext refuses");

    [Fact]
    public void A_hidden_secret_and_a_listed_name_pass() => Verify.None(ContractBoundaryRules.CheckSecrets(Of("ContractGood")));

    [Theory]
    [InlineData("src/Sindri/Aw.Sindri.Host/Aw.Sindri.Host.csproj", "../Aw.Sindri.Ui.Phone/Http/*.cs", "src/Sindri/Aw.Sindri.Ui.Phone/Http/*.cs")]   // the two real lines that this rule replaced
    [InlineData("tests/Aw.RemoteLink.Tests/Aw.RemoteLink.Tests.csproj", "../../src/Sindri/Aw.Sindri.Ui.Phone/Http/*.cs", "src/Sindri/Aw.Sindri.Ui.Phone/Http/*.cs")]
    [InlineData("src/A/A.csproj", "../B/Http/*.cs", "src/B/Http/*.cs")]
    [InlineData("src/A/A.csproj", "..\\B\\X.cs", "src/B/X.cs")]
    [InlineData("tests/A.Tests/A.Tests.csproj", "Own.cs;../../src/B/X.cs", "src/B/X.cs")]
    [InlineData("src/A/A.csproj", "../../tests/B.Tests/X.cs", "tests/B.Tests/X.cs")]
    public void Compiling_another_projects_source_is_reported(string project, string include, string file) =>
        Verify.Exactly(ContractBoundaryRules.CheckCompileItems([(project, Project(include))]), ContractBoundaryRules.Id, $"{project} compiles {file}");

    [Theory]
    [InlineData("src/A/A.csproj", "Gen/X.cs")]
    [InlineData("tests/A.Tests/A.Tests.csproj", "../B.Tests/Shared.cs")]
    [InlineData("tests/A.Tests/A.Tests.csproj", "../../src/Sindri/Aw.Sindri.Ui.iOS.Host/Fixtures/StillClock.cs")]
    public void Own_files_test_helpers_and_the_mac_only_head_pass(string project, string include) =>
        Verify.None(ContractBoundaryRules.CheckCompileItems([(project, Project(include))]));

    private static string Project(string include) => $"<Project><ItemGroup><Compile Include=\"{include}\" /></ItemGroup></Project>";

    private static IEnumerable<Type> Of(string fixture) =>
        typeof(FixtureSet).Assembly.GetTypes().Where(t => t.Namespace == $"Aw.Architecture.Tests.Fixtures.{fixture}");
}
