using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Features.Install;

namespace Aw.Hooks.Tests.Install;

public sealed class HookInstallerTests
{
    private static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    private static IEnumerable<string> Commands(JsonNode? list) =>
        (list as JsonArray ?? []).SelectMany(static g => g!["hooks"] as JsonArray ?? new JsonArray(g.DeepClone())).Select(static h => (string)h!["command"]!);

    private static string Only(JsonNode? list) => Assert.Single(Commands(list), static c => c.EndsWith("# aw:native", StringComparison.Ordinal));

    [Theory, Trait("Lane", "integration")]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("cursor")]
    [InlineData("antigravity")]
    public async Task Install_registers_the_absolute_binary_and_a_second_run_changes_nothing(string provider)
    {
        using var box = new InstallBox();
        var file = provider switch { "claude" => box.Claude, "codex" => box.Codex, "cursor" => box.Cursor, _ => box.Antigravity };

        var first = await box.Install("--provider", provider);
        var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        var second = await box.Install("--provider", provider);

        Assert.Equal(0, first.Exit);
        Assert.Contains($"'{box.Binary}' pre-tool-use --provider {provider} --only ", text, StringComparison.Ordinal);
        Assert.Contains("block-destructive", text, StringComparison.Ordinal);
        Assert.Contains("already as wanted", second.Out, StringComparison.Ordinal);
        Assert.Equal(text, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Upgrade_replaces_every_bash_entry_keeps_opt_in_hooks_and_leaves_a_persons_hooks()
    {
        using var box = new InstallBox();
        _ = InstallBox.Write(box.Claude, string.Join('\n',
            """{""",
            """  "model": "opus",""",
            """  "hooks": {""",
            """    "PreToolUse": [""",
            """      {"matcher": "Bash", "hooks": [{"type": "command", "command": "~/.claude/hooks/block-destructive.sh"}, {"type": "command", "command": "~/mine/check.sh"}]},""",
            """      {"matcher": "^Bash$", "hooks": [{"type": "command", "command": "/h/.claude/hooks/heavy-nudge.sh # aw:heavy-nudge"}]},""",
            """      {"matcher": "Write", "hooks": [{"type": "command", "command": "lint # team:lint"}]}""",
            """    ],""",
            """    "Stop": [{"hooks": [{"type": "command", "command": "/h/.claude/hooks/hook-run.sh aw:trait-check-stop /h/.claude/hooks/trait-check.sh # aw:trait-check-stop"}]}],""",
            """    "SessionStart": [{"hooks": [{"type": "command", "command": "~/.claude/hooks/prism-context.sh"}, {"type": "command", "command": "~/.claude/hooks/bridge-context.sh"}]}]""",
            """  }""",
            """}"""));

        var run = await box.Install("--provider", "claude");

        Assert.Equal(0, run.Exit);
        var text = await File.ReadAllTextAsync(box.Claude, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(".claude/hooks/", text, StringComparison.Ordinal);
        var root = Read(box.Claude);
        Assert.Equal("opus", (string?)root["model"]);
        var pre = root["hooks"]!["PreToolUse"]!.AsArray();
        Assert.Equal("~/mine/check.sh", Assert.Single(Commands(new JsonArray(pre[0]!.DeepClone()))));
        Assert.Equal("Bash", (string?)pre[0]!["matcher"]);
        Assert.Contains("heavy-nudge", Only(pre), StringComparison.Ordinal);
        Assert.Contains("lint # team:lint", Commands(pre), StringComparer.Ordinal);
        Assert.Contains("trait-check", Only(root["hooks"]!["Stop"]), StringComparison.Ordinal);
        Assert.Equal(75, (int?)root["hooks"]!["Stop"]![0]!["hooks"]![0]!["timeout"]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Codex_entries_keep_their_place_and_a_change_asks_for_trust()
    {
        using var box = new InstallBox();
        _ = InstallBox.Write(box.Codex, string.Join('\n',
            """{"hooks":{"PreToolUse":[""",
            """  {"matcher":"^(Bash|exec_command)$","hooks":[{"type":"command","command":"'/s/hooks/adapters/codex.sh' '/s/hooks/block-destructive.sh' # aw:block-destructive"}]},""",
            """  {"hooks":[{"type":"command","command":"theirs"}]},""",
            """  {"matcher":".*","hooks":[{"type":"command","command":"'/s/hooks/adapters/codex.sh' '/s/hooks/retry-gate.sh' # aw:retry-gate"}]}]}}"""));

        var first = await box.Install("--provider", "codex");
        var second = await box.Install("--provider", "codex");

        var commands = Commands(Read(box.Codex)["hooks"]!["PreToolUse"]).ToList();
        Assert.Equal(2, commands.Count);
        Assert.EndsWith("# aw:native", commands[0], StringComparison.Ordinal);
        Assert.Equal("theirs", commands[1]);
        Assert.Contains("run /hooks and trust", first.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("/hooks and trust", second.Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Antigravity_folds_the_named_bash_hooks_and_leaves_other_names()
    {
        using var box = new InstallBox();
        _ = InstallBox.Write(box.Antigravity, string.Join('\n',
            """{"aw:block-destructive":{"PreToolUse":[{"matcher":"run_command","hooks":[{"type":"command","command":"x"}]}]},""",
            """ "aw:fleet":{"Stop":[{"type":"command","command":"y"}]},""",
            """ "aw:sindri-turn-hooks":{"Stop":[{"type":"command","command":"z"}]},""",
            """ "mine":{"Stop":[{"type":"command","command":"m"}]}}"""));

        _ = await box.Install("--provider", "antigravity");

        var root = Read(box.Antigravity);
        Assert.Equal(["aw:native", "aw:sindri-turn-hooks", "mine"], root.Select(static e => e.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal("*", (string?)root["aw:native"]!["PreToolUse"]![0]!["matcher"]);
        Assert.Contains("evolution-agy", (string?)root["aw:native"]!["PostToolUse"]![0]!["hooks"]![0]!["command"], StringComparison.Ordinal);
        Assert.Contains("pre-invocation", (string?)root["aw:native"]!["PreInvocation"]![0]!["command"], StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Cursor_gets_flat_entries_a_version_and_each_shell_guard_once()
    {
        using var box = new InstallBox();

        _ = await box.Install("--provider", "cursor");

        var root = Read(box.Cursor);
        Assert.Equal(1, (int?)root["version"]);
        var shell = Only(root["hooks"]!["beforeShellExecution"]);
        var tool = Only(root["hooks"]!["preToolUse"]);
        Assert.Contains("block-push-main", shell, StringComparison.Ordinal);
        Assert.DoesNotContain("block-push-main", tool, StringComparison.Ordinal);
        Assert.Contains("rtk-rewrite", tool, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_symlink_its_mode_and_the_comments_survive()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var box = new InstallBox();
        var real = Path.Combine(box.Root, "dotfiles", "settings.json");
        _ = InstallBox.Write(real, string.Join('\n',
            """{""",
            """  // my model""",
            """  "model": "opus",""",
            """  "hooks": {""",
            """    /* mine */""",
            """    "Notification": [{"hooks": [{"type": "command", "command": "say hi"}]}],""",
            """  },""",
            """}"""));
        File.SetUnixFileMode(real, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(box.Claude)!);
        _ = File.CreateSymbolicLink(box.Claude, real);

        var run = await box.Install("--provider", "claude", "--packs", "safety");

        Assert.Equal(0, run.Exit);
        Assert.Equal(real, new FileInfo(box.Claude).LinkTarget);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(real));
        var text = await File.ReadAllTextAsync(real, TestContext.Current.CancellationToken);
        Assert.Contains("// my model", text, StringComparison.Ordinal);
        Assert.Contains("/* mine */", text, StringComparison.Ordinal);
        Assert.Contains("say hi", text, StringComparison.Ordinal);
        Assert.Contains("aw:native", text, StringComparison.Ordinal);
        _ = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(box.Claude)!, "*.aw-bak-*"));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("{ broken")]
    [InlineData("[1]")]
    [InlineData("""{"hooks": "no"}""")]
    [InlineData("""{"hooks": {}, "hooks": {}}""")]
    public async Task A_corrupt_file_is_copied_left_alone_and_the_other_agents_are_done(string text)
    {
        using var box = new InstallBox();
        _ = InstallBox.Write(box.Codex, text);

        var run = await box.Install("--provider", "claude,codex,cursor,antigravity");

        Assert.Equal(1, run.Exit);
        Assert.Contains("codex hooks: ", run.Error, StringComparison.Ordinal);
        Assert.Contains("AW-HOOK-010", run.Error, StringComparison.Ordinal);
        Assert.Contains("1 of 4 agents (AW-HOOK-011)", run.Error, StringComparison.Ordinal);
        Assert.Equal(text, await File.ReadAllTextAsync(box.Codex, TestContext.Current.CancellationToken));
        Assert.Equal(text, await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(Path.Combine(box.Root, ".codex"), "*.aw-bak-*")), TestContext.Current.CancellationToken));
        Assert.All([box.Claude, box.Cursor, box.Antigravity], static f => Assert.True(File.Exists(f)));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("""{"hooks": null}""")]
    [InlineData("""{"hooks": null, "model": {"Stop": 1}}""")]
    [InlineData(" \n")]
    public async Task A_null_or_missing_hooks_object_gets_the_entries(string text)
    {
        using var box = new InstallBox();
        _ = InstallBox.Write(box.Claude, text);

        var run = await box.Install("--provider", "claude");

        Assert.Equal(0, run.Exit);
        var root = JsonNode.Parse(await File.ReadAllTextAsync(box.Claude, TestContext.Current.CancellationToken))!;
        Assert.NotNull(root["hooks"]!["Stop"]);
        Assert.Equal(text.Contains("model", StringComparison.Ordinal), root["model"] is not null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_link_to_nothing_is_refused()
    {
        using var box = new InstallBox();
        _ = Directory.CreateDirectory(Path.GetDirectoryName(box.Claude)!);
        _ = File.CreateSymbolicLink(box.Claude, Path.Combine(box.Root, "gone.json"));

        var run = await box.Install("--provider", "claude");

        Assert.Equal(1, run.Exit);
        Assert.Contains("symlink to a file that is missing", run.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(box.Root, "gone.json")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Target_dir_is_the_only_home_touched()
    {
        using var box = new InstallBox();
        var home = Path.Combine(box.Root, "agent-homes", "codex");

        var run = await box.Install("--provider", "codex", "--target-dir", home, "--packs", "safety,worktree,secrets");

        Assert.Equal(0, run.Exit);
        Assert.Contains("block-worktree-add", Only(Read(Path.Combine(home, "hooks.json"))["hooks"]!["PreToolUse"]), StringComparison.Ordinal);
        Assert.False(File.Exists(box.Codex));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Dry_run_needs_no_binary_and_writes_nothing()
    {
        using var box = new InstallBox(binary: false);

        var dry = await box.Install("--provider", "claude,codex,cursor,antigravity", "--dry-run");
        var real = await box.Install("--provider", "claude");

        Assert.Equal(0, dry.Exit);
        Assert.Contains("[dry-run] would change", dry.Out, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(box.Root));
        Assert.Equal(1, real.Exit);
        Assert.Contains("aw-hook is not there", real.Error, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pack_is_added_and_removed_without_touching_the_others()
    {
        using var box = new InstallBox();
        _ = await box.Install("--provider", "claude");
        var before = await File.ReadAllTextAsync(box.Claude, TestContext.Current.CancellationToken);

        _ = await box.Install("--provider", "claude", "--packs", "probe");
        var probe = Commands(Read(box.Claude)["hooks"]!["PreToolUse"]).ToList();
        _ = await box.Install("--provider", "claude", "--packs", "probe", "--uninstall");

        Assert.Contains(probe, static c => c.EndsWith("--only probe-log # aw:probe", StringComparison.Ordinal));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(before), Read(box.Claude)));

        _ = await box.Install("--provider", "claude", "--uninstall");
        Assert.DoesNotContain("aw:", await File.ReadAllTextAsync(box.Claude, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_opt_outs_leave_their_hook_out()
    {
        using var box = new InstallBox { ["AW_NO_PROMPT_SORT"] = "1", ["AW_NO_CLAUDE_BYPASS"] = "1" };

        _ = await box.Install("--provider", "claude");

        var text = await File.ReadAllTextAsync(box.Claude, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("prompt-sort", text, StringComparison.Ordinal);
        Assert.DoesNotContain("aw:bash-permission", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("install")]
    [InlineData("install", "--provider", "emacs")]
    [InlineData("install", "--provider", "claude", "--packs", "nope")]
    [InlineData("install", "--provider", "claude", "--target-dir")]
    [InlineData("install", "--provider", "claude,codex", "--target-dir", "/x")]
    [InlineData("install", "--provider", "claude", "--force")]
    [InlineData("exec", "--provider", "claude", "x.sh")]
    [InlineData("hook-run", "aw:x", "x.sh")]
    public async Task Bad_usage_and_the_retired_verbs_exit_2(params string[] args)
    {
        using var box = new InstallBox();

        var run = await box.Run(args, stdin: "");

        Assert.Equal(2, run.Exit);
        Assert.Contains("usage: ", run.Error, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_retired_legacy_switch_fails_loudly()
    {
        using var box = new InstallBox { ["AW_HOOK_LEGACY"] = "1" };

        var run = await box.Run(["pre-tool-use", "--provider", "claude"], """{"tool_name":"Bash","tool_input":{"command":"ls"}}""");

        Assert.Equal(2, run.Exit);
        Assert.Contains("AW-HOOK-012", run.Error, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"a":1,"b":2,"c":3}""", "b", """{"a":1,"c":3}""")]
    [InlineData("""{"a":1,"b":2}""", "b", """{"a":1}""")]
    [InlineData("""{"a":1,"b":2}""", "a", """{"b":2}""")]
    [InlineData("""{"a":1}""", "a", "{}")]
    [InlineData("""{"a":1 /* x, */, "b":2}""", "b", """{"a":1 /* x, */}""")]
    [InlineData("""{"a":1}""", "z", """{"a":1}""")]
    public void Removing_a_member_takes_its_comma(string text, string name, string expected) =>
        Assert.Equal(expected, JsonText.Remove(text, parent: null, name));

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{}""")]
    [InlineData("""{"hooks":{}}""")]
    [InlineData("""{"a":1,}""")]
    [InlineData("""{"hooks":{"E":[0],"F":1}, "é":"ü"}""")]
    public void Setting_a_member_gives_readable_json_with_the_rest_unchanged(string text)
    {
        var after = JsonNode.Parse(JsonText.Set(text, "hooks", "E", new JsonArray(1)), documentOptions: JsonText.Lenient)!.AsObject();
        var before = JsonNode.Parse(text, documentOptions: JsonText.Lenient)!.AsObject();

        Assert.Equal(1, (int?)after["hooks"]!["E"]![0]);
        Assert.All(before.Where(static m => m.Key != "hooks"), m => Assert.True(JsonNode.DeepEquals(m.Value, after[m.Key])));
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_the_hooks_on_the_policys_advisory_list_can_be_skipped()
    {
        using var policy = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "config", "policy", "hook-budgets.json")));
        string[] Names(string list) => [.. policy.RootElement.GetProperty(list).EnumerateArray().Select(static e => e.GetString() ?? "")];

        Assert.Equal(
            Names("advisory").Order(StringComparer.Ordinal),
            HookPacks.Rows.Select(static r => r.Handler).Where(HookBudgetPolicy.IsAdvisory).Order(StringComparer.Ordinal));
        Assert.All(Names("mandatory"), static name => Assert.False(HookBudgetPolicy.IsAdvisory(name), name));
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("not inside the repository");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_settings_template_holds_what_the_installer_writes()
    {
        using var template = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "config", "settings.json")));
        var command = template.RootElement.GetProperty("hooks").GetProperty("PermissionRequest")[0].GetProperty("hooks")[0].GetProperty("command").GetString();
        Assert.Equal(HookEntry.PermissionCommand, command);
    }
}
