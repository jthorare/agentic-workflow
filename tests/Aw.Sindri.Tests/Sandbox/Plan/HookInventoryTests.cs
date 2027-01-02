using System.Text.RegularExpressions;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>The hook inventory against the hooks that are actually installed (sandbox spec §3.1): a hook that can't run fails open, so a drift here switches a guard off silently.</summary>
public sealed partial class HookInventoryTests
{
    [Fact, Trait("Lane", "unit")]
    public void Native_dispatch_keeps_guards_drops_all_four_exemptions_and_blocks_on_a_missing_mount()
    {
        const string Settings = """{"hooks":{"PreToolUse":[{"hooks":[{"command":"/state/bin/cs/current/aw-hook pre-tool-use --provider claude --only block-destructive,send-gate"}]}]}}""";
        var filtered = DroppedHooks.WithoutDroppedHooks(Settings);
        Assert.NotNull(filtered);
        Assert.Contains("--sandbox --exclude external-write-guard,record-teammate-name,scope-gate,send-gate", filtered, StringComparison.Ordinal);
        Assert.Contains("exit 2", filtered, StringComparison.Ordinal);
        Assert.Equal(filtered, DroppedHooks.WithoutDroppedHooks(filtered));
    }

    [Fact, Trait("Lane", "unit")]
    public void Native_dispatch_checks_the_quoted_executable_in_an_install_path_with_spaces()
    {
        const string PathWord = "'/home/a b/bin/cs/current/aw-hook'";
        var guarded = PersonalHooks.Guard(PathWord + " stop --provider claude", "Stop");
        Assert.StartsWith("[ -x " + PathWord + " ]", guarded, StringComparison.Ordinal);
        Assert.Contains(" --sandbox ", guarded, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AgenticWorkflow.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory);
    }

    private static string Sources() => string.Join('\n', Directory.GetFiles(Path.Combine(RepoRoot(), "src", "Hooks"), "*.cs", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(File.ReadAllText));

    [Fact, Trait("Lane", "unit")]
    public void Hook_inventory_matches_the_handlers_aw_hook_registers()
    {
        var registered = Registration.Matches(Sources()).Select(static m => m.Groups["name"].Value).Order(StringComparer.Ordinal);

        Assert.Equal(registered, HookInventory.Scripts.Select(static s => s.Name).Order(StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_state_path_the_hooks_use_is_in_the_inventory()
    {
        var used = StatePath.Matches(Sources()).Select(static m => m.Groups["path"].Value).Distinct(StringComparer.Ordinal).ToList();

        Assert.Contains("judge/sessions", used, StringComparer.Ordinal);
        Assert.Contains("context-guard", used, StringComparer.Ordinal);
        Assert.All(used, static path => Assert.True(
            path == "bin/cs/current/commands.json"   // in the C# build, which a session mounts whole
                || HookInventory.StatePaths.Any(e => string.Equals(path, e.Path, StringComparison.Ordinal) || path.StartsWith(e.Path + "/", StringComparison.Ordinal)),
            $"AW_STATE_DIR/{path} is used by aw-hook and is not in the inventory"));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_inventory_binds_what_the_spec_names()
    {
        var kinds = HookInventory.StatePaths.ToDictionary(e => e.Path, e => e.Kind, StringComparer.Ordinal);

        Assert.Equal(StatePathKind.ReadWrite, kinds["judge"]);
        Assert.Equal(StatePathKind.ReadWrite, kinds["locks"]);
        Assert.Equal(StatePathKind.PerLaunchDir, kinds["logs"]);
        Assert.Equal(StatePathKind.PerLaunchDir, kinds["probe"]);
        Assert.Equal(StatePathKind.PerLaunchDir, kinds["digests"]);
        Assert.Equal(StatePathKind.ReadOnly, kinds["context-guard"]);
        Assert.Equal(StatePathKind.ReadWrite, kinds["context-guard/state"]);
        Assert.Equal(StatePathKind.ReadOnly, kinds["bin-r1b"]);
        Assert.Equal(StatePathKind.ReadOnly, kinds["hooks"]);
        Assert.Equal(StatePathKind.Absent, kinds["meta"]);
        Assert.Equal(StatePathKind.Absent, kinds["bin/aw-meta"]);
        Assert.All(HookInventory.StatePaths, e => Assert.False(string.IsNullOrWhiteSpace(e.UsedBy), e.Path));
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_a_hook_that_answers_allow_is_dropped_and_only_a_rewriting_hook_has_its_forms_denied()
    {
        Assert.All(HookInventory.Scripts.Where(s => s.Treatment == HookTreatment.Drop), s => Assert.True(s.AnswersPermissions, s.Name));
        Assert.All(HookInventory.Scripts.Where(s => s.Treatment == HookTreatment.KeepDenyRewrites), s => Assert.True(s.RewritesInput && s.RewritePrefix is { Length: > 0 }, s.Name));
        Assert.All(HookInventory.Scripts, s => Assert.False(string.IsNullOrWhiteSpace(s.Why), s.Name));
        Assert.Equal(HookInventory.Scripts.Count, HookInventory.Scripts.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count());
    }

    [GeneratedRegex("\\badd\\(\"(?<name>[a-z-]+)\",", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Registration { get; }

    // The three ways the code names a place in the state folder.
    [GeneratedRegex("\\bState \\+ \"/(?<path>[a-z][A-Za-z0-9_./-]*[A-Za-z0-9])|(?:StateSubdir|DirectoryFor)\\(\"[A-Z_]+\", \"(?<path>[^\"]+)\"", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StatePath { get; }
}
