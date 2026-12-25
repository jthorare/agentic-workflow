using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The profile's 'sandbox:' section (sandbox spec §9, SB18; SB-0).</summary>
public sealed class SandboxProfileTests : IDisposable
{
    private const string Base = "schemaVersion: 1\nuser: thor\nrepos:\n  - { name: web, path: /work/web }\n";
    private static readonly string[] _everyKey =
    [
        "sandbox:",
        "  limits: { memory: 8GiB, cpu: 25%, tasks: 1024, sessions: 2, total: 50%, wallGrace: 5m, homeTmpfs: 128MiB, parkMax: 12h }",
        "  fs:",
        "    homeAllow: [ { path: .cargo, mode: ro }, { path: .nuget/packages, mode: rw } ]",
        "    denyExtra: [ /srv/secrets ]",
        "  network:",
        "    mode: learn",
        "    groups: { model: [ api.anthropic.com ], packages: [ \"*.nuget.org\", registry.npmjs.org ] }",
        "  repos:",
        "    web:",
        "      homeAllow: [ { path: .gem } ]",
        "      groups: [ packages ]",
        "      hosts: [ example.org ]",
        "      cachePaths: [ .cache/pip ]",
        "      login: { source: separate-login }",
        "      prepare: { dirs: [ { dir: sindri, tool: npm ci, allowScripts: [ better-sqlite3 ] } ] }",
        "      allowPush: true",
        "  inner: on",
        "  credentials: { github: agent-app }",
        "  login: { source: separate-login, targets: { codex: owner-copy } }",
        "  attended: { wall: 8h }",
        "",
    ];

    private readonly ProfileFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task Missing_sandbox_section_uses_defaults_and_keeps_the_hash()
    {
        _files.Write(Base);
        var plain = (await _files.Source.Load(Token)).Value;

        Assert.Null(plain.Profile.Sandbox);
        Assert.DoesNotContain("sandbox", System.Text.Json.JsonSerializer.Serialize(plain.Profile, ProfileFiles.Options), StringComparison.Ordinal);
        _files.Write(Base + "sandbox:\n  inner: off\n");
        Assert.NotEqual(plain.Hash, (await _files.Source.Load(Token)).Value.Hash);
        _files.Write(Base);
        Assert.Equal(plain.Hash, (await _files.Source.Load(Token)).Value.Hash);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_profile_without_a_sandbox_section_has_the_canonical_json_it_had_before_SB0() =>
        Golden.Match(System.Text.Json.JsonSerializer.Serialize(new SindriProfile(1, "thor"), ProfileFiles.Options) + "\n", typeof(SandboxProfileTests).Assembly, "Golden/Sandbox/profile-without-sandbox.json", Normalization.None);

    [Fact, Trait("Lane", "integration")]
    public async Task An_empty_sandbox_section_is_valid_and_changes_the_hash()
    {
        _files.Write(Base);
        var plain = (await _files.Source.Load(Token)).Value;
        _files.Write(Base + "sandbox: {}\n");

        var empty = await _files.Source.Load(Token);

        Assert.True(empty.IsSuccess);
        Assert.NotEqual(plain.Hash, empty.Value.Hash);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_defaults_are_the_specs()
    {
        Assert.Equal(("auto", "50%", 2048, 3, "60%", "10m", "256MiB", "24h", "off"),
            (SandboxDefaults.Memory, SandboxDefaults.Cpu, SandboxDefaults.Tasks, SandboxDefaults.Sessions, SandboxDefaults.Total,
             SandboxDefaults.WallGrace, SandboxDefaults.HomeTmpfs, SandboxDefaults.ParkMax, SandboxDefaults.AttendedWall));
        Assert.Equal((ModelLoginSource.OwnerCopy, NetworkMode.Enforce, InnerSandbox.Auto, GithubCredentials.None, SandboxMode.Enforce),
            (SandboxDefaults.Login, SandboxDefaults.Network, SandboxDefaults.Inner, SandboxDefaults.Github, SandboxDefaults.Mode));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Every_documented_key_reads()
    {
        _files.Write(Base + string.Join('\n', _everyKey) + "\n");

        var sandbox = (await _files.Source.Load(Token)).Value.Profile.Sandbox!;

        Assert.Equal((2, NetworkMode.Learn, InnerSandbox.On, GithubCredentials.AgentApp, ModelLoginSource.SeparateLogin, "8h"),
            (sandbox.Limits!.Sessions, sandbox.Network!.Mode, sandbox.Inner, sandbox.Credentials!.Github, sandbox.Login!.Source, sandbox.Attended!.Wall));
        Assert.Equal(ModelLoginSource.OwnerCopy, sandbox.Login.Targets!["codex"]);
        Assert.Equal(ModelLoginSource.SeparateLogin, sandbox.Repos!["web"].Login!.Source);
        Assert.Equal("npm ci", sandbox.Repos["web"].Prepare!.Dirs![0].Tool);
        Assert.True(sandbox.Repos["web"].AllowPush);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Profile_token_credentials_and_repo_allowPush_round_trip_and_appear_in_diff()
    {
        _files.Write(Base + "sandbox:\n  credentials: { github: profile-token }\n  repos:\n    web: { allowPush: true }\n");

        var loaded = (await _files.Source.Load(Token)).Value;

        Assert.Equal(GithubCredentials.ProfileToken, loaded.Profile.Sandbox!.Credentials!.Github);
        Assert.True(loaded.Profile.Sandbox.Repos!["web"].AllowPush);
        var paths = ProfileDiff.Between(new SindriProfile(1, "thor"), loaded.Profile);
        Assert.Contains("sandbox.credentials.github", paths, StringComparer.Ordinal);
        Assert.Contains("sandbox.repos.web.allowPush", paths, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(100)]
    [InlineData(1000)]
    public async Task An_old_profile_with_any_number_of_sessions_loads_and_the_key_is_named_as_retired(int sessions)
    {
        _files.Write(Base + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"sandbox:\n  limits: {{ sessions: {sessions} }}\n"));

        var result = await _files.Source.Load(Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.Equal("sandbox.limits.sessions does nothing: Sindri no longer counts agents, and a new start waits only for memory or disk (fix: remove the key)", RetiredProfileKeys.For(result.Value.Profile));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("limits: { tasks: 0 }", "sandbox.limits.tasks")]
    [InlineData("limits: { tasks: 5000000 }", "sandbox.limits.tasks")]
    [InlineData("network: { groups: { model: [ a..b.test ] } }", "sandbox.network.groups.model")]
    [InlineData("limits: { memory: lots }", "sandbox.limits.memory")]
    [InlineData("limits: { cpu: 150% }", "sandbox.limits.cpu")]
    [InlineData("limits: { total: 0% }", "sandbox.limits.total")]
    [InlineData("limits: { wallGrace: soon }", "sandbox.limits.wallGrace")]
    [InlineData("limits: { parkMax: 1y }", "sandbox.limits.parkMax")]
    [InlineData("limits: { homeTmpfs: big }", "sandbox.limits.homeTmpfs")]
    [InlineData("attended: { wall: never }", "sandbox.attended.wall")]
    [InlineData("network: { groups: { model: [ \"https://x.test\" ] } }", "sandbox.network.groups.model")]
    [InlineData("network: { groups: { \"\": [ a.test ] } }", "sandbox.network.groups")]
    [InlineData("network: { groups: { model: [ 169.254.169.254 ] } }", "sandbox.network.groups.model")]
    [InlineData("repos: { web: { hosts: [ 169.254.0.1 ] } }", "sandbox.repos.web.hosts")]
    [InlineData("fs: { homeAllow: [ { path: /etc } ] }", "sandbox.fs.homeAllow")]
    [InlineData("fs: { denyExtra: [ relative/path ] }", "sandbox.fs.denyExtra")]
    [InlineData("repos: { web: { groups: [ \"\" ] } }", "sandbox.repos.web.groups")]
    public async Task A_bad_value_names_its_key_path(string block, string path)
    {
        _files.Write(Base + "sandbox:\n  " + block + "\n");

        var result = await _files.Source.Load(Token);

        Assert.False(result.IsSuccess);
        Assert.Contains(path, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Sandbox_mode_global_and_per_repo_round_trip_and_appear_in_diff()
    {
        _files.Write(Base + "sandbox:\n  mode: off\n  repos:\n    web: { mode: enforce }\n");

        var loaded = (await _files.Source.Load(Token)).Value;

        Assert.Equal(SandboxMode.Off, loaded.Profile.Sandbox!.Mode);
        Assert.Equal(SandboxMode.Enforce, loaded.Profile.Sandbox.Repos!["web"].Mode);
        var paths = ProfileDiff.Between(new SindriProfile(1, "thor"), loaded.Profile);
        Assert.Contains("sandbox.mode", paths, StringComparer.Ordinal);
        Assert.Contains("sandbox.repos.web.mode", paths, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, null, SandboxMode.Enforce)]
    [InlineData(SandboxMode.Enforce, null, SandboxMode.Enforce)]
    [InlineData(SandboxMode.Off, null, SandboxMode.Off)]
    [InlineData(SandboxMode.Off, SandboxMode.Enforce, SandboxMode.Enforce)]
    [InlineData(SandboxMode.Enforce, SandboxMode.Off, SandboxMode.Off)]
    [InlineData(null, SandboxMode.Off, SandboxMode.Off)]
    public void Sandbox_mode_resolver_prefers_per_repo_then_global_then_default_enforce(SandboxMode? global, SandboxMode? repo, SandboxMode expected)
    {
        var settings = new SandboxSettings(
            Mode: global,
            Repos: repo is null ? null : new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["web"] = new(Mode: repo) });

        Assert.Equal(expected, SandboxModeResolver.For(settings, Core.Ids.RepoName.From("web")));
        Assert.Equal(expected, SandboxModeResolver.For(settings, "web"));
        Assert.Equal(global ?? SandboxMode.Enforce, SandboxModeResolver.For(settings, Core.Ids.RepoName.From("other")));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("mode: disabled")]
    [InlineData("repos: { web: { mode: disabled } }")]
    [InlineData("login: { source: shared-login }")]
    [InlineData("repos: { web: { login: { source: nope } } }")]
    [InlineData("login: { targets: { codex: nope } }")]
    [InlineData("agentHome: owner")]
    [InlineData("credentials: { github: token }")]
    public async Task An_unknown_source_or_key_is_a_profile_error(string block)
    {
        _files.Write(Base + "sandbox:\n  " + block + "\n");

        Assert.False((await _files.Source.Load(Token)).IsSuccess);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_approve_preview_lists_sandbox_paths()
    {
        var before = new SindriProfile(1, "thor");
        var after = before with { Sandbox = new SandboxSettings(Limits: new SandboxLimits(Sessions: 2), Login: new SandboxLogin(Source: ModelLoginSource.SeparateLogin)) };

        var paths = ProfileDiff.Between(before, after);

        Assert.Equal(["sandbox.limits.sessions", "sandbox.login.source"], paths);
    }
}
