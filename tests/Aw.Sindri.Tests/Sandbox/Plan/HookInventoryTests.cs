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

    private static IReadOnlyList<string> HookFiles() =>
        [.. Directory.GetFiles(Path.Combine(RepoRoot(), "config", "hooks"), "*.sh", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal)];

    /// <summary>The config/lib files a hook really loads: a lib/x.sh named on a non-comment line of a hook, then any config/lib file a found lib names on a non-comment line (lib/y.sh or a sibling y.sh), until nothing new comes in.</summary>
    private static IReadOnlyList<string> SourcedLibs() => LibClosure(Path.Combine(RepoRoot(), "config", "lib"), HookFiles());

    internal static IReadOnlyList<string> LibClosure(string libDir, IEnumerable<string> hookFiles)
    {
        static IEnumerable<string> Code(string file) => File.ReadAllLines(file).Where(line => !line.TrimStart().StartsWith('#'));

        var found = new SortedSet<string>(
            hookFiles.SelectMany(Code).SelectMany(line => LibRef.Matches(line).Select(m => m.Groups["n"].Value)).Where(n => File.Exists(Path.Combine(libDir, n + ".sh"))),
            StringComparer.Ordinal);
        var queue = new Queue<string>(found);
        while (queue.TryDequeue(out var name))
        {
            foreach (var n in Code(Path.Combine(libDir, name + ".sh")).SelectMany(line => SiblingRef.Matches(line).Select(m => m.Groups["n"].Value)))
            {
                if (File.Exists(Path.Combine(libDir, n + ".sh")) && found.Add(n))
                {
                    queue.Enqueue(n);
                }
            }
        }

        return [.. found.Select(n => Path.Combine(libDir, n + ".sh"))];
    }

    /// <summary>The state paths named on non-comment lines of the files, in any of the four spellings of the state dir (the bash twin is config/hooks/tests/hook-inventory.test.sh).</summary>
    internal static IReadOnlyList<string> StatePathsUsed(IEnumerable<string> files) =>
        [.. files
            .SelectMany(File.ReadAllLines)
            .Where(line => !line.TrimStart().StartsWith('#'))
            .SelectMany(line => StatePath.Matches(line).Select(m => m.Groups["p"].Value.TrimEnd('/', '"', '}')))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    [Fact, Trait("Lane", "unit")]
    public void State_path_scan_sees_every_spelling_and_skips_comments()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var file = Path.Combine(dir, "h.sh");
            File.WriteAllText(
                file,
                "a=\"${AW_STATE_DIR:-$HOME/.agentic-workflow}/p-one/x\"\n"
                + "b=\"${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/p-two\"\n"
                + "c=\"${AW_STATE_DIR}/p-three\"\n"
                + "d=\"$AW_STATE_DIR/p-four\"\n"
                + "e=\"$AW_STATE_DIR/policy/${id//\\//-}.mode\"\n"
                + "  # $AW_STATE_DIR/p-comment\n");

            Assert.Equal(["p-four", "p-one/x", "p-three", "p-two", "policy"], StatePathsUsed([file]));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Lib_closure_follows_a_lib_sourced_by_a_lib()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var lib = Directory.CreateDirectory(Path.Combine(dir, "lib")).FullName;
            var hook = Path.Combine(dir, "h.sh");
            File.WriteAllText(hook, ". lib/a.sh\n# lib/zz.sh\n");
            File.WriteAllText(Path.Combine(lib, "a.sh"), ". \"$(dirname \"${BASH_SOURCE[0]}\")/b.sh\"\n# c.sh\n");
            File.WriteAllText(Path.Combine(lib, "b.sh"), ". lib/c.sh\n");
            File.WriteAllText(Path.Combine(lib, "c.sh"), "x=1\n");
            File.WriteAllText(Path.Combine(lib, "zz.sh"), "x=1\n");

            Assert.Equal(["a.sh", "b.sh", "c.sh"], [.. LibClosure(lib, [hook]).Select(Path.GetFileName)]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static IEnumerable<HookScript> ScriptRows() => HookInventory.Scripts.Where(s => s.Source.StartsWith("config/hooks/", StringComparison.Ordinal));

    private static HookScript RowFor(string file) =>
        HookInventory.Scripts.Single(s => string.Equals(s.Source, "config/hooks/" + Path.GetFileName(file), StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public void Hook_inventory_matches_config_hooks()
    {
        var installed = HookFiles().Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(installed, [.. ScriptRows().Select(s => s.Name).Order(StringComparer.Ordinal)]);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_native_and_mod_rows_are_installed_where_they_say()
    {
        var settings = File.ReadAllText(Path.Combine(RepoRoot(), "config", "settings.json"));

        foreach (var row in HookInventory.Scripts.Where(s => !s.Source.StartsWith("config/hooks/", StringComparison.Ordinal)))
        {
            Assert.True(
                string.Equals(row.Source, "config/settings.json", StringComparison.Ordinal) ? settings.Contains("--only " + row.Name + " # aw:native", StringComparison.Ordinal) : Directory.Exists(Path.Combine(RepoRoot(), row.Source)),
                $"{row.Name}: not found in {row.Source}");
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_permission_answering_column_matches_what_the_hooks_print()
    {
        foreach (var file in HookFiles())
        {
            var answers = AllowDecision.IsMatch(File.ReadAllText(file));
            var entry = RowFor(file);

            Assert.True(entry.AnswersPermissions == answers, $"{entry.Name}: inventory says {entry.AnswersPermissions}, the script says {answers}");
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_rewrites_column_matches_what_the_hooks_print()
    {
        foreach (var file in HookFiles())
        {
            var rewrites = File.ReadAllText(file).Contains("updatedInput", StringComparison.Ordinal);
            var entry = RowFor(file);

            Assert.True(entry.RewritesInput == rewrites, $"{entry.Name}: inventory says {entry.RewritesInput}, the script says {rewrites}");
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_state_path_the_hooks_use_is_in_the_inventory()
    {
        var files = HookFiles().Concat(SourcedLibs()).ToList();
        var used = StatePathsUsed(files);

        Assert.NotEmpty(used);
        foreach (var path in used)
        {
            Assert.True(
                HookInventory.StatePaths.Any(e => string.Equals(path, e.Path, StringComparison.Ordinal) || path.StartsWith(e.Path + "/", StringComparison.Ordinal)),
                $"AW_STATE_DIR/{path} is used by a hook and is not in the inventory");
        }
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

    [GeneratedRegex("permissionDecision\"?\\s*:\\s*\"allow\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AllowDecision { get; }

    [GeneratedRegex("lib/(?<n>[A-Za-z0-9_-]+)\\.sh", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LibRef { get; }

    [GeneratedRegex("(?<n>[A-Za-z0-9_-]+)\\.sh", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SiblingRef { get; }

    [GeneratedRegex("(?:\\$\\{AW_STATE_DIR:-(?:\\$HOME|\\$\\{HOME:-\\})/\\.agentic-workflow\\}|\\$\\{AW_STATE_DIR\\}|\\$AW_STATE_DIR)/(?<p>[A-Za-z0-9_./-]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StatePath { get; }
}
