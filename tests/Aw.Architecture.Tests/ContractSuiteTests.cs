using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-PORT-003 over the real packages, and the rule proven on made-up ports and test files.</summary>
[Trait("Lane", "integration")]
public sealed class ContractSuiteTests
{
    private const string Port = "Aw.Made.Core.Git.IProofGit";

    [Fact]
    public void Every_port_with_an_adapter_has_a_contract_class()
    {
        var tests = Path.Combine(Solution.RepoRoot, "tests");
        var allowed = File.ReadAllLines(Path.Combine(tests, "Aw.Architecture.Tests", "PortsWithoutContract.txt"))
            .Where(static l => l.Length > 0 && l[0] != '#').ToList();
        var ports = ContractSuiteRules.AdapterPorts(Production.Assemblies.SelectMany(static a => a.GetTypes()));
        Assert.NotEmpty(ports);

        // why: bin and obj hold no source of ours, and walking them costs more than reading the files
        var sources = Directory.EnumerateDirectories(tests)
            .SelectMany(static project => Directory.EnumerateFiles(project).Concat(Directory.EnumerateDirectories(project)
                .Where(static d => Path.GetFileName(d) is not ("bin" or "obj"))
                .SelectMany(static d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))))
            .Where(static f => Path.GetFileName(f).Contains("Contract", StringComparison.Ordinal) && f.EndsWith(".cs", StringComparison.Ordinal))
            .Select(File.ReadAllText);

        Verify.None(ContractSuiteRules.Check(ports, sources, allowed));
    }

    [Theory]
    [InlineData("public abstract class ProofGitContractTests { protected abstract IProofGit Create(); }")]
    [InlineData("public abstract partial class ProofGitContract { protected abstract IProofGit Create(); }")]
    [InlineData("internal static class ProofGitContract { internal static Task Reads(IProofGit git) => git.Read(); }")]
    [InlineData("/// <summary>The contract every <see cref=\"IProofGit\"/> honours.</summary>\npublic abstract class ProofGitContract { protected abstract Fixture Create(); }")]
    public void A_port_with_a_contract_class_passes(string source) =>
        Verify.None(ContractSuiteRules.Check([Port], [source], []));

    [Theory]
    [InlineData("public sealed class ProofGitTests { private readonly IProofGit _git = new FakeProofGit(); }")]
    [InlineData("public sealed class OtherContractTests : OtherContract { private sealed class Git : IProofGit; }")]
    [InlineData("// class ProofGitContract is still to come\npublic sealed class ProofGitTests { private readonly IProofGit _git; }")]
    [InlineData("public abstract class OtherContract { protected abstract IProofGitHost Create(); }")]
    public void A_port_without_a_contract_class_is_reported(string source) =>
        Verify.Exactly(ContractSuiteRules.Check([Port], [source], []), ContractSuiteRules.Id, Port);

    [Fact]
    public void A_listed_port_passes_until_it_has_a_contract_class()
    {
        Verify.None(ContractSuiteRules.Check([Port], [], [Port]));
        Verify.Exactly(ContractSuiteRules.Check([Port], ["abstract class GitContract { abstract IProofGit Create(); }"], [Port]),
            ContractSuiteRules.Id, Port + " is listed");
    }

    [Fact]
    public void A_listed_port_that_is_gone_is_reported() =>
        Verify.Exactly(ContractSuiteRules.Check([], [], [Port]), ContractSuiteRules.Id, Port + " is listed");

    [Fact]
    public void Only_a_Core_interface_with_an_Infrastructure_class_is_a_port()
    {
        Type[] types =
        [
            typeof(Fixtures.ContractSuite.Core.IStored), typeof(Fixtures.ContractSuite.Core.IPure),
            typeof(Fixtures.ContractSuite.Infrastructure.SqlStored), typeof(Fixtures.ContractSuite.Features.Pure),
        ];

        Assert.Equal(["Aw.Architecture.Tests.Fixtures.ContractSuite.Core.IStored"], ContractSuiteRules.AdapterPorts(types), StringComparer.Ordinal);
    }
}
