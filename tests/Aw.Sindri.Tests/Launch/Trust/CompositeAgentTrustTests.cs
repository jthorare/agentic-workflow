using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Launch.Trust;

/// <summary>Composed agent trust updates and cleans up both Claude Code and Antigravity configs, including through DI registration.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class CompositeAgentTrustTests : IDisposable
{
    private const string Worktree = "/repo/.claude/worktrees/sindri-open-LCH-42";
    private readonly string _home = Directory.CreateTempSubdirectory("aw-composite-trust-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private string ClaudeConfig => Path.Combine(_home, ".claude.json");

    private string AntigravityConfig => Path.Combine(_home, ".gemini", "antigravity-cli", "settings.json");

    [Fact]
    public async Task AddSindriLauncher_registers_composed_trust_for_claude_and_antigravity()
    {
        var sindriHome = Path.Combine(_home, ".agentic-workflow", "sindri-app");
        await using var provider = new ServiceCollection()
            .AddSindriLauncher(key => key switch { "HOME" => _home, "CLAUDE_CONFIG_DIR" => _home, _ => null }, new SindriSettings(sindriHome, Path.Combine(sindriHome, "profile.yaml")))
            .BuildServiceProvider();

        var trust = provider.GetRequiredService<IAgentTrust>();

        var trusted = await trust.Trust(Worktree, TestContext.Current.CancellationToken);
        Expect.True(trusted.IsSuccess);

        var claude = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(ClaudeConfig, TestContext.Current.CancellationToken))!;
        var agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(AntigravityConfig, TestContext.Current.CancellationToken))!;
        Expect.True(claude["projects"]?[Worktree]?["hasTrustDialogAccepted"]?.GetValue<bool>() == true);
        Assert.Contains(Worktree, (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>()), StringComparer.Ordinal);

        var untrusted = await trust.Untrust(Worktree, TestContext.Current.CancellationToken);
        Expect.True(untrusted.IsSuccess);

        claude = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(ClaudeConfig, TestContext.Current.CancellationToken))!;
        agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(AntigravityConfig, TestContext.Current.CancellationToken))!;
        Expect.True(claude["projects"]?[Worktree] is null);
        Assert.DoesNotContain(Worktree, (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Untrust_still_cleans_healthy_adapter_when_an_earlier_adapter_fails()
    {
        await File.WriteAllTextAsync(ClaudeConfig, "{broken", TestContext.Current.CancellationToken);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(AntigravityConfig)!);   // why: AntigravityConfig sits in a subdirectory
        await File.WriteAllTextAsync(AntigravityConfig, """{"trustedWorkspaces":["/keep","@WT"]}""".Replace("@WT", Worktree, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        var composite = new CompositeAgentTrust(new ClaudeCodeTrust(ClaudeConfig), new AntigravityTrust(AntigravityConfig));

        var result = await composite.Untrust(Worktree, TestContext.Current.CancellationToken);

        Expect.True(result.IsError);
        Expect.Equal(SindriErrors.LaunchTrustUnavailable.Code, result.Error.Code);
        var agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(AntigravityConfig, TestContext.Current.CancellationToken))!;
        Expect.Sequence(["/keep"], (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>() ?? string.Empty));
    }
}
