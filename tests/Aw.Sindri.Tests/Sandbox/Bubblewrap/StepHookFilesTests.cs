using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Tests.Sandbox.Bubblewrap;

/// <summary>
/// Every hook file a Step reads from its config directory holds no dropped hook (#4712): the separate-login agent homes of both targets and the owner-copy Codex home,
/// as #4650 did for the owner-copy Claude Code home.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class StepHookFilesTests
{
    private const string Awh = "/home/o/.agentic-workflow/hooks";
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('f', 32));
    private static readonly AgentId _claude = AgentId.From("claude-code");
    private static readonly AgentId _codex = AgentId.From("codex");
    private static readonly string[] _droppedHooks = ["external-write-guard", "record-teammate-name", "scope-gate", "send-gate"];

    // A kept guard and the four dropped hooks, as the Claude Code lever installers write them.
    private static readonly string _claudeSettings = Hooks(
        "/h/block-destructive.sh # aw:block-destructive",
        "/h/external-write-guard.sh # aw:external-write-guard",
        "/h/record-teammate-name.sh # aw:record-teammate-name",
        "/h/hook-run.sh aw:scope-gate /h/scope-gate.sh # aw:scope-gate",
        "/h/hook-run.sh aw:send-gate /h/send-gate.sh # aw:send-gate");

    // The same through the Codex adapter, as providers/codex/install-hooks.sh writes it.
    private static readonly string _codexHooks = Hooks([.. new[] { "block-destructive" }.Concat(_droppedHooks).Select(id => $"'{Awh}/adapters/codex.sh' '{Awh}/{id}.sh' # aw:{id}")]);

    private static string Hooks(params string[] commands) =>
        "{ \"model\": \"x\", \"hooks\": { \"PreToolUse\": [ "
        + string.Join(", ", commands.Select(c => $"{{ \"matcher\": \".*\", \"hooks\": [ {{ \"type\": \"command\", \"command\": \"{c}\" }} ] }}"))
        + " ] } }";

    private static void AssertFiltered(string text)
    {
        Assert.All(_droppedHooks, hook => Assert.DoesNotContain(hook, text, StringComparison.Ordinal));
        Assert.Contains("block-destructive.sh", text, StringComparison.Ordinal);
        Assert.Contains("\"model\"", text, StringComparison.Ordinal);
    }

    // The host file the session sees at a path: the last mount that covers it wins, as the binds are applied in order.
    private static string HostPathOf(PreparedLogin prepared, string sandboxPath)
    {
        var mount = prepared.Mounts.Last(m => string.Equals(sandboxPath, m.SandboxPath, StringComparison.Ordinal) || sandboxPath.StartsWith(m.SandboxPath + "/", StringComparison.Ordinal));
        return mount.HostPath + sandboxPath[mount.SandboxPath.Length..];
    }

    [Fact]
    public async Task Separate_login_claude_home_holds_no_dropped_hook_after_prepare()
    {
        using var home = new FakeSeparateHome(LoginState.Ready);
        await File.WriteAllTextAsync(home.ClaudeHome + "/settings.json", _claudeSettings, TestContext.Current.CancellationToken);

        var prepared = await home.Source().Prepare(_claude, _launch, TestContext.Current.CancellationToken);

        Assert.True(prepared.IsSuccess);
        AssertFiltered(await File.ReadAllTextAsync(home.ClaudeHome + "/settings.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Separate_login_codex_home_holds_no_dropped_hook_after_prepare()
    {
        using var home = new FakeSeparateHome(LoginState.Ready);
        await File.WriteAllTextAsync(home.CodexHome + "/hooks.json", _codexHooks, TestContext.Current.CancellationToken);

        var prepared = await home.Source().Prepare(_codex, _launch, TestContext.Current.CancellationToken);

        Assert.True(prepared.IsSuccess);
        AssertFiltered(await File.ReadAllTextAsync(home.CodexHome + "/hooks.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Separate_login_hook_file_without_a_dropped_hook_is_left_byte_for_byte()
    {
        using var home = new FakeSeparateHome(LoginState.Ready);
        const string settings = "{ // the owner's note\n  \"model\": \"x\",\n}\n";
        await File.WriteAllTextAsync(home.ClaudeHome + "/settings.json", settings, TestContext.Current.CancellationToken);

        var prepared = await home.Source().Prepare(_claude, _launch, TestContext.Current.CancellationToken);

        Assert.True(prepared.IsSuccess);
        Assert.Equal(settings, await File.ReadAllTextAsync(home.ClaudeHome + "/settings.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Separate_login_hook_file_that_is_not_json_refuses_the_launch()
    {
        using var home = new FakeSeparateHome(LoginState.Ready);
        const string broken = "{ \"hooks\": /h/send-gate.sh";
        await File.WriteAllTextAsync(home.ClaudeHome + "/settings.json", broken, TestContext.Current.CancellationToken);

        var refused = await home.Source().Prepare(_claude, _launch, TestContext.Current.CancellationToken);

        Assert.True(refused.IsError);
        Assert.Contains("settings.json", refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal(broken, await File.ReadAllTextAsync(home.ClaudeHome + "/settings.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Owner_copy_codex_home_reads_a_filtered_copy_and_the_owners_file_is_left_as_it_was()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        await File.WriteAllTextAsync(home.Root + "/.codex/hooks.json", _codexHooks, TestContext.Current.CancellationToken);

        var prepared = (await home.Source().Prepare(_codex, _launch, TestContext.Current.CancellationToken)).Value;

        var seen = HostPathOf(prepared, home.Root + "/.codex-run/hooks.json");
        Assert.StartsWith(prepared.Handle.Value + "/", seen, StringComparison.Ordinal);
        AssertFiltered(await File.ReadAllTextAsync(seen, TestContext.Current.CancellationToken));
        Assert.Equal(_codexHooks, await File.ReadAllTextAsync(home.Root + "/.codex/hooks.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Owner_copy_codex_hooks_that_cannot_be_parsed_are_not_copied_and_not_bound()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        await File.WriteAllTextAsync(home.Root + "/.codex/hooks.json", "{ \"hooks\": /h/send-gate.sh", TestContext.Current.CancellationToken);

        var prepared = (await home.Source().Prepare(_codex, _launch, TestContext.Current.CancellationToken)).Value;

        Assert.False(File.Exists(prepared.Handle.Value + "/hooks.json"));
        Assert.DoesNotContain(prepared.Mounts, m => m.SandboxPath.EndsWith("/hooks.json", StringComparison.Ordinal));
    }
}
