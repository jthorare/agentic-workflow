using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Host.CodexHooks;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.CodexHooks;

/// <summary>Doctor's 'codex-hooks-trust' row. The recipe of the hashes was checked against the 34 entries Codex had trusted on one computer (2027-01-01).</summary>
[Lane(TestLane.Integration)]
public sealed class DoctorCodexTrustTests : IDisposable
{
    private const string Guard = """{"type":"command","command":"'/s/bin/cs/current/aw-hook' pre-tool-use --provider codex --only block-destructive # aw:native"}""";
    private const string Stop = """{"type":"command","command":"'/s/bin/cs/current/aw-hook' stop --provider codex --only done-gate # aw:native","timeout":75}""";
    private const string GuardHash = "sha256:ba4a99ce49059d05cb3f4d0bcd85eb0301b93ecec53f93513e6573fd7d06c054";
    private const string StopHash = "sha256:1e06482a5519c3e0f18e2e1965aa8cfa724d0c1c1571ac4659ba8f01a61ca3e9";

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string HooksFile => Path.Combine(_home.Path, "hooks.json");

    private void Hooks(string guard = Guard) => File.WriteAllText(
        HooksFile,
        $$$"""{"hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"theirs"}]},{"matcher":".*","hooks":[{{{guard}}}]}],"Stop":[{"matcher":"ignored","hooks":[{{{Stop}}}]}]}}""");

    private void Trust(params (string Key, string Hash)[] rows) => File.WriteAllText(
        Path.Combine(_home.Path, "config.toml"),
        "model = \"x\"\n\n[hooks.state]\n\n" + string.Concat(rows.Select(r => $"[hooks.state.\"{HooksFile}:{r.Key}\"]\ntrusted_hash = \"{r.Hash}\"\n\n")));

    private async Task<DoctorCheck> Row() => Assert.Single(await new CodexTrustDoctorChecks(_home.Path).Run(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Trusted_entries_are_ok()
    {
        Hooks();
        Trust(("pre_tool_use:1:0", GuardHash), ("stop:0:0", StopHash));

        var row = await Row();

        Assert.Equal(("codex-hooks-trust", CheckState.Ok), (row.Name, row.State));
    }

    [Fact]
    public async Task A_changed_command_at_a_trusted_place_is_a_warning_that_names_the_step()
    {
        Hooks(Guard.Replace("block-destructive", "block-destructive,block-push-main", StringComparison.Ordinal));
        Trust(("pre_tool_use:1:0", GuardHash), ("stop:0:0", StopHash));

        var row = await Row();

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("skips 1 of 2", row.Detail, StringComparison.Ordinal);
        Assert.Contains("/hooks", row.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entries_never_trusted_are_a_warning()
    {
        Hooks();

        Assert.Contains("skips 2 of 2", (await Row()).Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"theirs"}]}]}}""")]
    public async Task Without_an_entry_of_ours_there_is_no_row(string? hooks)
    {
        if (hooks is not null)
        {
            await File.WriteAllTextAsync(HooksFile, hooks, TestContext.Current.CancellationToken);
        }

        Assert.Empty(await new CodexTrustDoctorChecks(_home.Path).Run(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_broken_file_is_a_warning_and_not_a_crash()
    {
        await File.WriteAllTextAsync(HooksFile, "{ nope", TestContext.Current.CancellationToken);

        Assert.Equal(CheckState.Warn, (await Row()).State);
    }
}
