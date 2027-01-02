using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-PORT-003 over the real packages, and the rule proven on made-up ports and test files.</summary>
[Trait("Lane", "integration")]
public sealed class ContractSuiteTests
{
    private const string Port = "Aw.Made.Core.Stores.IMadeStore";

    [Fact]
    public void Every_port_with_an_adapter_has_a_contract_class()
    {
        var tests = Path.Combine(Solution.RepoRoot, "tests");
        var allowed = File.ReadAllLines(Path.Combine(tests, "Aw.Architecture.Tests", "PortsWithoutContract.txt"))
            .Where(static l => l.Length > 0 && l[0] != '#').ToList();
        var ports = ContractSuiteRules.AdapterPorts(Production.Assemblies.SelectMany(static a => a.GetTypes()));
        Assert.NotEmpty(ports);

        // why: bin and obj hold no source of ours, and walking them costs more than reading the files; this project only holds samples of contracts
        var sources = Directory.EnumerateDirectories(tests)
            .Where(static project => Path.GetFileName(project) != "Aw.Architecture.Tests")
            .SelectMany(static project => Directory.EnumerateFiles(project).Concat(Directory.EnumerateDirectories(project)
                .Where(static d => Path.GetFileName(d) is not ("bin" or "obj"))
                .SelectMany(static d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))))
            .Where(static f => Path.GetFileName(f).Contains("Contract", StringComparison.Ordinal) && f.EndsWith(".cs", StringComparison.Ordinal))
            .Select(File.ReadAllText);

        Verify.None(ContractSuiteRules.Check(ports, sources, allowed));
    }

    [Theory]
    [InlineData("public abstract class MadeStoreContractTests { protected abstract IMadeStore Create(); }")]
    [InlineData("public abstract partial class MadeStoreContract { protected abstract IMadeStore Create(); }")]
    [InlineData("internal static class MadeStoreContract { internal static Task Reads(IMadeStore store) => store.Read(); }")]
    [InlineData("/// <summary>The contract every <see cref=\"IMadeStore\"/> honours.</summary>\npublic abstract class MadeStoreContract { protected abstract Fixture Create(); }")]
    public void A_port_with_a_contract_class_passes(string source) =>
        Verify.None(ContractSuiteRules.Check([Port], [source], []));

    [Theory]
    [InlineData("public sealed class MadeStoreTests { private readonly IMadeStore _store = new FakeMadeStore(); }")]
    [InlineData("public sealed class OtherContractTests : OtherContract { private sealed class Git : IMadeStore; }")]
    [InlineData("// class MadeStoreContract is still to come\npublic sealed class MadeStoreTests { private readonly IMadeStore _store; }")]
    [InlineData("public abstract class OtherContract { protected abstract IMadeStoreHost Create(); }")]
    public void A_port_without_a_contract_class_is_reported(string source) =>
        Verify.Exactly(ContractSuiteRules.Check([Port], [source], []), ContractSuiteRules.Id, Port);

    [Fact]
    public void A_listed_port_passes_until_it_has_a_contract_class()
    {
        Verify.None(ContractSuiteRules.Check([Port], [], [Port]));
        Verify.Exactly(ContractSuiteRules.Check([Port], ["abstract class GitContract { abstract IMadeStore Create(); }"], [Port]),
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
