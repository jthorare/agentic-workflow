using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Launch;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>
/// Issue 5402: inside a Step the kept rtk-rewrite hook rewrites a command and grants nothing, so the settings file Claude Code reads must also list the rewritten form of each command the Step allows, and nothing wider.
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class RewrittenAllowRulesTests
{
    private static string[] Allowed(string tool, IReadOnlyList<string>? installedHooks = null)
    {
        var policy = new StepPolicy([tool], StepPermissionMode.Default, Req.Worktree);
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, Req.WriteScope with { Policy = policy, Host = Req.Host with { InstalledHooks = installedHooks } }).Value;
        using var settings = JsonDocument.Parse(StepPolicyFile.Render(policy, SandboxPolicyOverlay.From(plan)));
        return [.. settings.RootElement.GetProperty("permissions").GetProperty("allow").EnumerateArray().Select(static r => r.GetString()!)];
    }

    private static string[] Rewritten(string tool, IReadOnlyList<string>? installedHooks = null) =>
        [.. Allowed(tool, installedHooks).Where(static r => r.StartsWith("Bash(rtk", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    private static string HookScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AgenticWorkflow.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory), "config", "hooks", "rtk-rewrite.sh");
    }

    [Theory]
    [InlineData("git status:*", "rtk git status:*")]
    [InlineData("git status", "rtk git status")]
    [InlineData("git diff *", "rtk git diff *")]
    [InlineData("git log --oneline:*", "rtk git log --oneline:*")]
    [InlineData("git show*", "rtk git show*")]
    [InlineData("vitest run:*", "rtk vitest run:*")]
    [InlineData("npm test:*", "rtk npm test:*")]
    [InlineData("npm run test:*", "rtk npm test:*")]
    [InlineData("npm run test:unit", "rtk npm test:unit")]
    [InlineData("npx tsc:*", "rtk tsc:*")]
    [InlineData("tsc --noEmit", "rtk tsc --noEmit")]
    [InlineData("cargo build --release:*", "rtk cargo build --release:*")]
    [InlineData("next build", "rtk next build")]
    public void A_listed_command_is_listed_in_the_form_the_hook_gives_it(string pattern, string rewritten)
    {
        var allowed = Allowed($"Bash({pattern})");

        Assert.Contains($"Bash({pattern})", allowed, StringComparer.Ordinal);   // why: in a compound line only the first command is rewritten, so the plain form stays listed for the others
        Assert.Equal([$"Bash({rewritten})"], Rewritten($"Bash({pattern})"));
    }

    [Theory]
    [InlineData("git:*")]
    [InlineData("git *")]
    public void A_whole_program_gets_only_the_forms_the_hook_produces(string pattern) =>
        Assert.Equal(
            ["Bash(rtk git diff:*)", "Bash(rtk git log:*)", "Bash(rtk git push:*)", "Bash(rtk git show:*)", "Bash(rtk git status:*)"],
            Rewritten($"Bash({pattern})"));

    [Theory]
    [InlineData("Bash(git add:*)")]
    [InlineData("Bash(git commit:*)")]
    [InlineData("Bash(sindri workflow complete:*)")]
    [InlineData("Bash(npm install:*)")]
    [InlineData("Bash(tsconfig-check:*)")]
    [InlineData("Bash(npx prettier:*)")]
    [InlineData("Bash(eslint:*)")]       // 'rtk lint <name>' runs any program of that name, so the hook leaves eslint alone in a Step
    [InlineData("Bash(npx eslint:*)")]
    [InlineData("Bash")]                 // already covers every form
    [InlineData("Read")]
    public void A_tool_the_hook_does_not_rewrite_adds_no_rtk_rule(string tool) =>
        Assert.Empty(Rewritten(tool));

    [Fact]
    public void Without_the_hook_no_rtk_rule_is_added() =>
        Assert.Empty(Rewritten("Bash(git status:*)", ["block-destructive"]));

    [Fact]
    public void Every_command_the_hook_script_rewrites_has_its_form()
    {
        var commands = File.ReadAllLines(HookScript()).Select(static l => RewriteCase.Match(l)).Where(static m => m.Success)
            .SelectMany(static m => Quoted.Matches(m.Groups["cases"].Value)).Select(static m => m.Groups["command"].Value.Trim())
            .Where(static c => !c.Contains("eslint", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

        Assert.Contains("git status", commands, StringComparer.Ordinal);
        Assert.Contains("npx tsc", commands, StringComparer.Ordinal);
        Assert.All(commands, static c => Assert.True(Rewritten($"Bash({c}:*)").Length == 1, "no rtk form for: " + c));
    }

    [GeneratedRegex("^\\s+(?<cases>\".*)\\) REWRITTEN=\"rtk ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RewriteCase { get; }

    [GeneratedRegex("\"(?<command>[^\"$]+)(?:\\$NL)?\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Quoted { get; }
}
