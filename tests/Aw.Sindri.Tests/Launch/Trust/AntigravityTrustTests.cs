using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch.Trust;

/// <summary>Antigravity CLI's settings file against a temp directory (never HOME): pre-trusting a worktree updates only trustedWorkspaces.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class AntigravityTrustTests : IDisposable
{
    private const string Worktree = "/repo/.claude/worktrees/sindri-open-LCH-1";
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-agy-trust-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Config => Path.Combine(_dir, ".gemini", "antigravity-cli", "settings.json");

    private AntigravityTrust Make() => new(Config);

    private JsonObject Read() => (JsonObject)JsonNode.Parse(File.ReadAllText(Config))!;

    private static string[] Workspaces(JsonObject root) =>
        [.. (root["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>() ?? string.Empty)];

    [Fact]
    public async Task A_missing_file_is_created_with_only_trustedWorkspaces()
    {
        var result = await Make().Trust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        var root = Read();
        Expect.Sequence([Worktree], Workspaces(root));
        Expect.Equal(1, root.Count);
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Config));
    }

    [Fact]
    public async Task Every_other_key_and_the_file_mode_survive()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(
            Config,
            """{"allowNonWorkspaceAccess":true,"editor":"nvim","editorMode":"vim","model":"neon-high","permissions":{"allow":["Bash"]},"trustedWorkspaces":["/other"],"vimInsertFirst":true,"big":12345678901234567890}""" + "\n",
            TestContext.Current.CancellationToken);
        File.SetUnixFileMode(Config, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        var result = await Make().Trust(Worktree + "/", TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        var raw = await File.ReadAllTextAsync(Config, TestContext.Current.CancellationToken);
        var root = (JsonObject)JsonNode.Parse(raw)!;
        Expect.Sequence(["/other", Worktree], Workspaces(root));
        Expect.True(root["allowNonWorkspaceAccess"]!.GetValue<bool>());
        Expect.Equal("nvim", root["editor"]!.GetValue<string>());
        Expect.Equal("vim", root["editorMode"]!.GetValue<string>());
        Expect.Equal("neon-high", root["model"]!.GetValue<string>());
        Expect.Equal("Bash", root["permissions"]!["allow"]![0]!.GetValue<string>());
        Expect.True(root["vimInsertFirst"]!.GetValue<bool>());
        Expect.True(raw.Contains("12345678901234567890", StringComparison.Ordinal));
        Expect.True(raw.EndsWith('\n'));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(Config));
        Expect.Equal(0, Directory.GetFiles(Path.GetDirectoryName(Config)!).Count(f => !f.EndsWith("settings.json", StringComparison.Ordinal) && !f.EndsWith(".sindri.lock", StringComparison.Ordinal)));   // no temp file left
    }

    [Fact]
    public async Task An_existing_file_without_trustedWorkspaces_keeps_all_keys_and_adds_the_array()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, """{"editorMode":"vim","model":"neon"}""", TestContext.Current.CancellationToken);

        var result = await Make().Trust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        var root = Read();
        Expect.Equal("vim", root["editorMode"]!.GetValue<string>());
        Expect.Equal("neon", root["model"]!.GetValue<string>());
        Expect.Sequence([Worktree], Workspaces(root));
    }

    [Fact]
    public async Task An_already_trusted_directory_writes_nothing()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, """{"trustedWorkspaces":["@WT"]}""".Replace("@WT", Worktree, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var before = File.GetLastWriteTimeUtc(Config);
        File.SetLastWriteTimeUtc(Config, before.AddHours(-1));
        var stamp = File.GetLastWriteTimeUtc(Config);

        var result = await Make().Trust(Worktree + "/", TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        Expect.Equal(stamp, File.GetLastWriteTimeUtc(Config));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[1,2]")]
    [InlineData("""{"trustedWorkspaces":{}}""")]
    [InlineData("""{"trustedWorkspaces":"oops"}""")]
    [InlineData("""{"trustedWorkspaces":null}""")]
    public async Task An_unusable_file_is_refused_and_left_untouched(string content)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, content, TestContext.Current.CancellationToken);

        var result = await Make().Trust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsError);
        Expect.Equal(SindriErrors.LaunchTrustUnavailable.Code, result.Error.Code);
        Expect.Equal(content, await File.ReadAllTextAsync(Config, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_writer_that_changes_the_file_after_the_read_is_not_overwritten()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, """{"model":"old"}""", TestContext.Current.CancellationToken);
        var raced = false;
        var trust = new AntigravityTrust(Config)
        {
            AfterRead = () =>
            {
                if (!raced)
                {
                    raced = true;
                    File.WriteAllText(Config, """{"model":"new","theirs":true}""");
                }
            },
        };

        var result = await trust.Trust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        var root = Read();
        Expect.Sequence([Worktree], Workspaces(root));
        Expect.Equal("new", root["model"]!.GetValue<string>());
        Expect.True(root["theirs"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_held_lock_fails_the_call_after_its_wait_and_writes_nothing()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, """{"a":1}""", TestContext.Current.CancellationToken);
        await using var held = new FileStream(Config + ".sindri.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var trust = new AntigravityTrust(Config) { LockWait = TimeSpan.FromMilliseconds(200) };

        var result = await trust.Trust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsError);
        Expect.Equal("""{"a":1}""", await File.ReadAllTextAsync(Config, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Untrust_removes_only_matching_entries_and_preserves_other_keys()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(
            Config,
            """{"keep":1,"trustedWorkspaces":["/other","@WT","@WT/","/third"]}""".Replace("@WT", Worktree, StringComparison.Ordinal),
            TestContext.Current.CancellationToken);

        var result = await Make().Untrust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsSuccess);
        var root = Read();
        Expect.Sequence(["/other", "/third"], Workspaces(root));
        Expect.Equal(1, root["keep"]!.GetValue<int>());
    }

    [Fact]
    public async Task Untrust_of_an_absent_file_or_absent_entry_is_a_success_that_writes_nothing()
    {
        var missing = await Make().Untrust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(missing.IsSuccess);
        Expect.True(!File.Exists(Config));

        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, """{"keep":1,"trustedWorkspaces":["/other"]}""", TestContext.Current.CancellationToken);
        var before = File.GetLastWriteTimeUtc(Config);
        File.SetLastWriteTimeUtc(Config, before.AddHours(-1));
        var stamp = File.GetLastWriteTimeUtc(Config);

        var absent = await Make().Untrust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(absent.IsSuccess);
        Expect.Equal(stamp, File.GetLastWriteTimeUtc(Config));
    }

    [Fact]
    public async Task Untrust_refuses_an_unparseable_file_untouched()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Config)!);   // why: Config is a nested path under _dir
        await File.WriteAllTextAsync(Config, "{oops", TestContext.Current.CancellationToken);

        var result = await Make().Untrust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsError);
        Expect.Equal(SindriErrors.LaunchTrustUnavailable.Code, result.Error.Code);
        Expect.Equal("{oops", await File.ReadAllTextAsync(Config, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_relative_path_is_invalid()
    {
        var result = await Make().Trust("relative/dir", TestContext.Current.CancellationToken);

        Expect.True(result.IsError);
    }

    [Fact]
    public void PathFor_resolves_settings_json_under_HOME() =>
        Expect.Equal(
            Path.Combine("/Users/example", ".gemini", "antigravity-cli", "settings.json"),
            AntigravityTrust.PathFor(static key => key == "HOME" ? "/Users/example" : null));
}
