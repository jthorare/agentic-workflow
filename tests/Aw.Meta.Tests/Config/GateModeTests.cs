using Aw.Kernel.Json;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Gate;
using Aw.Meta.Host;
using Aw.Meta.Infrastructure.Config;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Config;

public sealed class GateModeTests
{
    private const string Head = """{"team":"t1","repo":"/w","lanes":["meta"]""";

    [Fact, Trait("Lane", "unit")]
    public void A_gate_built_without_a_mode_is_local()
    {
        var gate = GateConfig.Empty;

        Assert.Equal(("local", false), (gate.Mode, gate.IsCi));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("", "local", false)]
    [InlineData(""","gate":{"always":[],"docsOnly":[],"scopes":{}}""", "local", false)]
    [InlineData(""","gate":{"mode":"local"}""", "local", false)]
    [InlineData(""","gate":{"mode":"ci"}""", "ci", true)]
    public async Task The_mode_is_read_from_the_team_file_and_a_file_without_it_reads_local(string gate, string mode, bool ci)
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        await File.WriteAllTextAsync(path, Head + gate + "}", TestContext.Current.CancellationToken);

        var loaded = await config.Load(CancellationToken.None);

        Assert.True(loaded.IsSuccess, loaded.IsError ? loaded.Error.Message : string.Empty);
        Assert.Equal((mode, ci), (loaded.Value.Gate.Mode, loaded.Value.Gate.IsCi));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_local_gate_block_with_only_a_mode_loads_and_plans_like_a_file_without_a_gate_block()
    {
        var bare = await LoadGate(string.Empty);
        var local = await LoadGate(""","gate":{"mode":"local"}""");
        string[] changed = ["src/a.cs", "README.md", "docs/x.md"];

        foreach (var gate in new[] { bare, local })
        {
            Assert.Equal(("local", false, 0, 0, 0), (gate.Mode, gate.IsCi, gate.Always.Count, gate.DocsOnly.Count, gate.Scopes.Count));
            Assert.Null(gate.ParallelSteps);
        }

        Assert.Equal(ScopePlanner.Plan(changed, bare), ScopePlanner.Plan(changed, local), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(""","gate":{"mode":"ci"}""", "required", true)]
    [InlineData(""","gate":{"mode":"ci","checks":"all"}""", "all", true)]
    [InlineData(""","gate":{"mode":"ci","requireApproval":false}""", "required", false)]
    public async Task The_checks_and_the_approval_default_to_required_and_needed(string gate, string checks, bool approval)
    {
        var loaded = await LoadGate(gate);

        Assert.Equal((checks, approval), (loaded.Checks, loaded.RequireApproval));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_unknown_checks_value_is_refused_at_load()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        await File.WriteAllTextAsync(path, Head + ""","gate":{"mode":"ci","checks":"any"}}""", TestContext.Current.CancellationToken);

        var loaded = await config.Load(CancellationToken.None);

        Assert.True(loaded.IsError);
        Assert.Contains("gate.checks", loaded.Error.Message, StringComparison.Ordinal);
    }

    private static async Task<GateConfig> LoadGate(string gate)
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        await File.WriteAllTextAsync(path, Head + gate + "}", TestContext.Current.CancellationToken);
        var loaded = await config.Load(CancellationToken.None);
        Assert.True(loaded.IsSuccess, loaded.IsError ? loaded.Error.Message : string.Empty);
        return loaded.Value.Gate;
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_ci_mode_survives_a_save_and_a_load()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        var team = new TeamConfig("t1", "/w", ["meta"]) { Gate = GateConfig.Empty with { Mode = "ci" } };

        _ = await config.Save(team, CancellationToken.None);
        var loaded = await config.Load(CancellationToken.None);

        Assert.True(loaded.Value.Gate.IsCi);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("bogus")]
    [InlineData("CI")]
    [InlineData("")]
    public async Task Any_other_mode_is_refused_at_load_as_AW_META_003(string mode)
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        await File.WriteAllTextAsync(path, Head + ",\"gate\":{\"mode\":\"" + mode + "\"}}", TestContext.Current.CancellationToken);

        var loaded = await config.Load(CancellationToken.None);

        Assert.True(loaded.IsError);
        Assert.Equal("AW-META-003", loaded.Error.Code);
        Assert.Contains("gate.mode", loaded.Error.Message, StringComparison.Ordinal);
    }
}
