using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Sandbox.Resources;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>The SBPL profile rendered from a Seatbelt plan (sandbox spec §3.1, §3.2, SB-9a): rule order, the two loopback ports, canonical paths, escaping.</summary>
public sealed class SeatbeltProfileTests
{
    private static SandboxPlan Plan(SandboxRequest request)
    {
        var result = SandboxPlanner.Build(SandboxMechanism.Seatbelt, request);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static string Render(SandboxPlan plan, Func<string, string>? canonical = null, string runArea = Req.RunArea) => SeatbeltProfile.Render(plan, runArea, canonical);

    private static SandboxPlan WithMounts(params PlanMount[] mounts) => Plan(Req.WriteScope) with { Mounts = mounts };

    private static string[] Lines(string profile) => profile.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static void Match(string text, string golden) => Golden.Match(text, typeof(SeatbeltProfileTests).Assembly, "Sandbox/Plan/Golden/" + golden, Normalization.None);

    private static SandboxPlan ProcessPlan(params PlanGroup[] groups) => ProcessSandboxPlanner.Build(
        SandboxMechanism.Seatbelt,
        new ProcessSandboxRequest(
            LaunchId.From("LCH-" + new string('c', 32)),
            "toolkit:triage",
            Req.SindriHome + "/toolkits/triage/bin/triage",
            Req.RunArea,
            [new ResourceMount("state", Req.SindriHome + "/resources/toolkit/triage/db/state.sqlite")],
            new Dictionary<string, string>(StringComparer.Ordinal) { [ResourceEnv.Database("state")] = Req.SindriHome + "/resources/toolkit/triage/db/state.sqlite" },
            groups,
            new SandboxNetFacts("/run/user/1000/sindri/cd34ab12", 7480, 41235),
            Req.Host)).Value;

    [Fact, Trait("Lane", "unit")]
    public void A_process_profile_matches_its_golden() =>
        Match(SeatbeltProfile.RenderProcess(ProcessPlan(new PlanGroup("github", ["api.github.com"])), Req.RunArea), "seatbelt-process.sb");

    [Fact, Trait("Lane", "unit")]
    public void A_process_profile_names_the_resolved_path_of_its_run_area() =>
        Assert.Contains(
            Lines(SeatbeltProfile.RenderProcess(ProcessPlan() with { Mounts = [.. ProcessPlan().Mounts.Select(m => SeatbeltProcessPlan.IsPrivateTmp(m) ? m with { Source = "/var/run-area/tmp" } : m)] }, "/var/run-area", p => p.StartsWith("/var", StringComparison.Ordinal) ? "/private" + p : p)),
            l => l.StartsWith("(allow ", StringComparison.Ordinal) && l.EndsWith("(subpath \"/private/var/run-area/tmp\"))", StringComparison.Ordinal));   // why: no deny covers /var here, so the rule is the write-only form; the point is the resolved path

    [Fact, Trait("Lane", "unit")]
    public void A_read_only_path_of_a_process_under_the_emptied_home_is_readable_and_never_writable()
    {
        var repo = Req.Host.Home + "/repos/app";
        var plan = ProcessPlan() with { Mounts = [.. ProcessPlan().Mounts, new PlanMount(repo, PlanMountKind.ReadOnly, Reason: "read-only for toolkit:triage")] };

        var lines = Lines(SeatbeltProfile.RenderProcess(plan, Req.RunArea));

        Assert.Contains($"(allow file-read* (subpath \"{repo}\"))", lines, StringComparer.Ordinal);   // the home is denied first; the path is let back in for reading only
        Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-write*", StringComparison.Ordinal) && l.Contains(repo, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_process_with_no_connection_opens_no_loopback_port()
    {
        var lines = Lines(SeatbeltProfile.RenderProcess(ProcessPlan(), Req.RunArea));

        Assert.DoesNotContain(lines, l => l.Contains("remote ip", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_profile_allows_by_default_denies_the_network_and_all_writes_first()
    {
        var lines = Lines(Render(Plan(Req.WriteScope)));

        Assert.Equal("(version 1)", lines[0], StringComparer.Ordinal);
        Assert.Equal("(allow default)", lines[1], StringComparer.Ordinal);
        Assert.True(Array.IndexOf(lines, "(deny network*)") < Array.IndexOf(lines, "(deny file-write* (subpath \"/\"))"));
        Assert.Contains("(allow file-write* (literal \"/dev/null\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-write* (literal \"/dev/ptmx\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-write* (regex #\"^/dev/ttys[0-9]+$\"))", lines, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_sindris_port_and_the_proxys_port_on_localhost_are_open()
    {
        var lines = Lines(Render(Plan(Req.WriteScope)));

        Assert.Equal(["(allow network-outbound (remote ip \"localhost:7480\"))", "(allow network-outbound (remote ip \"localhost:41234\"))"], lines.Where(l => l.Contains("remote ip", StringComparison.Ordinal)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_deny_then_a_later_allow_under_it_render_in_that_order()
    {
        var lines = Lines(Render(WithMounts(
            new PlanMount("/", PlanMountKind.ReadOnly),
            new PlanMount("/home/o", PlanMountKind.Deny, Reason: "the home"),
            new PlanMount("/home/o/.dotnet", PlanMountKind.ReadOnly, Reason: "the SDK"),
            new PlanMount("/home/o/.nuget", PlanMountKind.ReadWrite, Reason: "packages"))));

        var deny = Array.IndexOf(lines, "(deny file-read* file-write* (subpath \"/home/o\"))");
        var readOnly = Array.IndexOf(lines, "(allow file-read* (subpath \"/home/o/.dotnet\"))");
        var readWrite = Array.IndexOf(lines, "(allow file-read* file-write* (subpath \"/home/o/.nuget\"))");
        Assert.True(deny > 0);
        Assert.True(readOnly > deny);
        Assert.True(readWrite > readOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_read_only_entry_under_a_writable_one_denies_writes_again()
    {
        var text = Render(WithMounts(
            new PlanMount("/", PlanMountKind.ReadOnly),
            new PlanMount("/work/x", PlanMountKind.ReadWrite),
            new PlanMount("/work/x/.git", PlanMountKind.ReadOnly)));

        Assert.True(text.IndexOf("(allow file-write* (subpath \"/work/x\"))", StringComparison.Ordinal) < text.IndexOf("(deny file-write* (subpath \"/work/x/.git\"))", StringComparison.Ordinal));
        Assert.DoesNotContain("(allow file-read* (subpath \"/work/x/.git\"))", text, StringComparison.Ordinal);   // nothing denied it, so no read rule
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_rule_is_preceded_by_its_reason()
    {
        var lines = Lines(Render(WithMounts(new PlanMount("/work/x", PlanMountKind.ReadWrite, Reason: "the run's worktree"))));
        var rule = Array.IndexOf(lines, "(allow file-write* (subpath \"/work/x\"))");

        Assert.Equal("; the run's worktree", lines[rule - 1]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Links_and_the_root_get_no_rule()
    {
        var text = Render(WithMounts(new PlanMount("/", PlanMountKind.ReadOnly), new PlanMount("/run/h/.venv", PlanMountKind.Link, "/home/o/.venv")));

        Assert.DoesNotContain(".venv", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(subpath \"/\")\n(allow", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/var/folders/ab/T/x", "/private/var/folders/ab/T/x")]
    [InlineData("/tmp", "/private/tmp")]
    [InlineData("/etc/hosts", "/private/etc/hosts")]
    [InlineData("/variable/x", "/variable/x")]
    [InlineData("/tmpfs", "/tmpfs")]
    [InlineData("/Users/o/etc", "/Users/o/etc")]
    [InlineData("/private/var/x", "/private/var/x")]
    public void The_default_canonicaliser_rewrites_exactly_var_tmp_and_etc(string path, string expected) => Assert.Equal(expected, SeatbeltProfile.MacOsCanonical(path));

    [Fact, Trait("Lane", "unit")]
    public void Rules_use_the_canonical_path_and_a_given_canonicaliser_replaces_the_default()
    {
        var plan = WithMounts(new PlanMount("/var/folders/T/run", PlanMountKind.ReadWrite));

        Assert.Contains("(allow file-write* (subpath \"/private/var/folders/T/run\"))", Render(plan), StringComparison.Ordinal);
        Assert.Contains("(allow file-write* (subpath \"/real/run\"))", Render(plan, _ => "/real/run"), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_quote_or_backslash_in_a_path_is_escaped_inside_the_string()
    {
        var text = Render(WithMounts(new PlanMount("/work/a\"b\\c", PlanMountKind.ReadWrite)));

        Assert.Contains("(subpath \"/work/a\\\"b\\\\c\")", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_newline_in_a_reason_cannot_start_a_rule()
    {
        var text = Render(WithMounts(new PlanMount("/work/x", PlanMountKind.ReadWrite, Reason: "one\n(allow file-write* (subpath \"/\"))")));

        Assert.DoesNotContain("\n(allow file-write* (subpath \"/\"))", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_write_scope_step_matches_its_golden() => Match(Render(Plan(Req.WriteScope)), "seatbelt-writescope.sb");

    [Fact, Trait("Lane", "unit")]
    public void An_attended_session_with_home_entries_matches_its_golden() =>
        Match(Render(Plan(Req.Attended with { Settings = new SandboxSettings(Fs: new SandboxFs(HomeAllow: [new HomeAllowEntry(".venv", MountMode.ReadWrite), new HomeAllowEntry(".config/gh", MountMode.ReadOnly)]), Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["web"] = new(CachePaths: [".cache/pip"]) }) })), "seatbelt-attended.sb");

    [Fact, Trait("Lane", "unit")]
    public void Unix_sockets_are_allowed_under_the_run_area_and_the_short_temp_directory_only_and_the_paths_are_canonical()
    {
        var plan = Plan(Req.WriteScope);

        var lines = Lines(Render(plan, p => p.Replace("/home/owner", "/c", StringComparison.Ordinal)));

        foreach (var area in new[] { "(subpath \"/c/.agentic-workflow/sindri-app/workflow/areas/run-1\")", "(subpath \"" + SandboxPaths.SeatbeltTemp(plan.Launch) + "\")", "(regex #\"^/private/tmp/(MSBuild[^/]*|[0-9a-f]+)$\")" })
        {
            Assert.Contains($"(allow network-bind (local unix-socket {area}))", lines, StringComparer.Ordinal);
            Assert.Contains($"(allow network-inbound (local unix-socket {area}))", lines, StringComparer.Ordinal);
            Assert.Contains($"(allow network-outbound (remote unix-socket {area}))", lines, StringComparer.Ordinal);
        }

        Assert.Equal(9, lines.Count(l => l.Contains("unix-socket", StringComparison.Ordinal) && !l.StartsWith(';')));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_run_area_comes_from_the_caller_not_from_where_the_plan_file_sits()
    {
        var plan = Plan(Req.WriteScope);

        var text = Render(plan, runArea: "/elsewhere/area");

        Assert.Contains("(allow network-bind (local unix-socket (subpath \"/elsewhere/area\")))", text, StringComparison.Ordinal);
        Assert.DoesNotContain($"(local unix-socket (subpath \"{Req.RunArea}\"))", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_short_temp_directory_is_writable()
    {
        var plan = Plan(Req.WriteScope);

        Assert.Contains($"(allow file-write* (subpath \"{SandboxPaths.SeatbeltTemp(plan.Launch)}\"))", Render(plan), StringComparison.Ordinal);
    }

    private static SandboxRequest MacShaped()
    {
        const string Home = "/Users/owner";
        const string Repo = Home + "/repos/web";
        const string Worktree = Repo + "/.claude/worktrees/sindri-x-1";
        const string Area = Home + "/.agentic-workflow/sindri-app/workflow/areas/run-1";
        static string Mac(string v) => v.Replace("/home/owner", Home, StringComparison.Ordinal);
        var host = Req.Host with
        {
            Home = Home,
            StateDir = Home + "/.agentic-workflow",
            SindriHome = Home + "/.agentic-workflow/sindri-app",
            CsBinDir = Mac(Req.CsBinDir),
            IsMacOs = true,
            Environment = Req.Host.Environment.ToDictionary(e => e.Key, e => Mac(e.Value), StringComparer.Ordinal),
            OtherHomes = ["/Users/other"],
        };
        var login = new PreparedLogin(
            ModelLoginSource.OwnerCopy,
            [new LoginMount(Home + "/.claude", Home + "/.claude", MountMode.ReadOnly), new LoginMount(Area + "/login", Home + "/.claude-run", MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["CLAUDE_CONFIG_DIR"] = Home + "/.claude-run" },
            [Home + "/.claude-run"],
            new LoginHandle(Area + "/login"));
        return Req.WriteScope with
        {
            Paths = new SandboxPaths(Repo, Repo + "/.git", Worktree, host.SindriHome + "/workflow/runs/x/s/1", Area),
            Policy = new StepPolicy([], StepPermissionMode.Default, Worktree),
            Host = host,
            Login = login,
        };
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mac_shaped_write_scope_step_matches_its_golden()
    {
        var text = Render(Plan(MacShaped()), runArea: "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1");

        Match(text, "seatbelt-mac.sb");
        Assert.Contains("(allow file-read* file-write* (subpath \"/Users/owner/repos/web/.claude/worktrees/sindri-x-1\"))", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("(deny file-read* file-write* (subpath \"/Users/owner\"))", StringComparison.Ordinal) < text.IndexOf("(subpath \"/Users/owner/repos/web/.claude/worktrees/sindri-x-1\")", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Denied_ancestors_of_worktree_run_directory_and_home_get_literal_metadata_only()
    {
        var lines = Lines(Render(Plan(MacShaped()), runArea: "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1"));

        foreach (var ancestor in new[]
        {
            "/Users/owner",
            "/Users/owner/.agentic-workflow",
            "/Users/owner/.agentic-workflow/sindri-app",
            "/Users/owner/.agentic-workflow/sindri-app/workflow",
            "/Users/owner/.agentic-workflow/sindri-app/workflow/areas",
            "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1",
            "/Users/owner/.agentic-workflow/sindri-app/workflow/runs",
            "/Users/owner/.agentic-workflow/sindri-app/workflow/runs/x",
            "/Users/owner/.agentic-workflow/sindri-app/workflow/runs/x/s",
            "/Users/owner/repos",
            "/Users/owner/repos/web",
            "/Users/owner/repos/web/.claude",
            "/Users/owner/repos/web/.claude/worktrees",
        })
        {
            Assert.Equal(1, lines.Count(l => string.Equals(l, $"(allow file-read-metadata (literal \"{ancestor}\"))", StringComparison.Ordinal)));
            Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-read*", StringComparison.Ordinal) && l.Contains($"\"{ancestor}\"", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-read-data", StringComparison.Ordinal) && l.Contains($"\"{ancestor}\"", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-read-metadata (subpath", StringComparison.Ordinal) && l.Contains($"\"{ancestor}\"", StringComparison.Ordinal));
        }
    }

    // Issue 6167: Claude Code examines every folder above its --settings file, so the file sits where each of those folders is already open to a look.
    [Fact, Trait("Lane", "unit")]
    public void The_agents_files_folder_is_read_only_and_every_folder_above_it_is_open_to_a_look()
    {
        const string Area = "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1";
        const string Files = Area + "/agent-files";
        var lines = Lines(Render(Plan(MacShaped()), runArea: Area));

        Assert.Equal([$"(allow file-read* (subpath \"{Files}\"))"], lines.Where(l => l.Contains(Files, StringComparison.Ordinal)), StringComparer.Ordinal);
        for (var folder = Area; folder.Length > "/Users".Length; folder = folder[..folder.LastIndexOf('/')])
        {
            Assert.Contains($"(allow file-read-metadata (literal \"{folder}\"))", lines, StringComparer.Ordinal);
            Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-write*", StringComparison.Ordinal) && l.Contains($"\"{folder}\"", StringComparison.Ordinal));
        }

        Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-read-metadata", StringComparison.Ordinal) && l.Contains("-sessions", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Xcrun_db_allow_rule_comes_after_per_user_tmpdir_deny()
    {
        var req = MacShaped();
        var env = new Dictionary<string, string>(req.Host.Environment, StringComparer.Ordinal) { ["TMPDIR"] = "/var/folders/r9/abc/T" };
        req = req with { Host = req.Host with { Environment = env } };
        var text = Render(Plan(req), runArea: "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1");

        var denyIdx = text.IndexOf("(deny file-read* file-write* (subpath \"/private/var/folders/r9/abc/T\"))", StringComparison.Ordinal);
        var allowIdx = text.IndexOf("(allow file-read* file-write* (regex #\"^/private/var/folders/[^/]+/[^/]+/T/xcrun_db[^/]*$\"))", StringComparison.Ordinal);
        Assert.True(denyIdx > 0, "expected per-user TMPDIR deny rule");
        Assert.True(allowIdx > denyIdx, "xcrun_db allow rule must come after TMPDIR deny in last-match-wins SBPL");
    }

    [Fact, Trait("Lane", "unit")]
    public void Antigravity_opens_localhost_loopback_while_other_agents_and_processes_stay_strict()
    {
        var agyPlan = Plan(Req.WriteScope with { Target = AgentId.From("antigravity") });
        var claudePlan = Plan(Req.WriteScope with { Target = AgentId.From("claude-code") });
        var agyLines = Lines(Render(agyPlan));
        var claudeLines = Lines(Render(claudePlan));
        var processLines = Lines(SeatbeltProfile.RenderProcess(ProcessPlan(new PlanGroup("github", ["api.github.com"])) with { Network = ProcessPlan().Network with { AllowLoopback = true } }, Req.RunArea));

        Assert.True(agyPlan.Network.AllowLoopback);
        Assert.Contains("(deny network*)", agyLines, StringComparer.Ordinal);
        Assert.Contains("(allow network-bind (local ip \"localhost:*\"))", agyLines, StringComparer.Ordinal);
        Assert.Contains("(allow network-inbound (local ip \"localhost:*\"))", agyLines, StringComparer.Ordinal);
        Assert.Contains("(allow network-outbound (remote ip \"localhost:*\"))", agyLines, StringComparer.Ordinal);
        Assert.False(claudePlan.Network.AllowLoopback);
        Assert.DoesNotContain(claudeLines, l => l.Contains("localhost:*", StringComparison.Ordinal));
        Assert.DoesNotContain(processLines, l => l.Contains("localhost:*", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_sandbox_with_all_of_loopback_still_cannot_reach_the_remote_port()
    {
        var lines = Lines(Render(Plan(Req.WriteScope with { Target = AgentId.From("antigravity"), Net = Req.WriteScope.Net with { RemotePort = 7411 } }))).ToList();

        var deny = lines.IndexOf("(deny network-outbound (remote ip \"localhost:7411\"))");
        Assert.True(deny > lines.IndexOf("(allow network-outbound (remote ip \"localhost:*\"))"), "SBPL is last-match-wins: the deny follows the allow");
    }

    [Fact, Trait("Lane", "unit")]
    public void Keychain_daemons_security_cli_and_ui_agents_stay_denied_while_security_server_is_left_open_for_dotnet_tls()
    {
        var lines = Lines(Render(Plan(MacShaped()), runArea: "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1"));

        Assert.Contains("(deny mach-lookup (global-name \"com.apple.securityd\") (global-name \"com.apple.securityd.xpc\") (global-name \"com.apple.secd\") (global-name \"com.apple.security.agent\") (global-name \"com.apple.security.agent.login\") (global-name \"com.apple.security.authhost\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(deny process-exec (literal \"/usr/bin/security\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(deny file-read* file-write* (subpath \"/Users/owner/Library/Keychains\"))", lines, StringComparer.Ordinal);
        Assert.DoesNotContain(lines, l => l.Contains("com.apple.SecurityServer", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Nested_dotnet_playwright_and_cache_bin_mounts_grant_literal_metadata_on_their_parents()
    {
        var lines = Lines(Render(Plan(MacShaped()), runArea: "/Users/owner/.agentic-workflow/sindri-app/workflow/areas/run-1"));

        Assert.Contains("(allow file-read* file-write* (subpath \"/Users/owner/.nuget/packages\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read-metadata (literal \"/Users/owner/.nuget\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read* (subpath \"/Users/owner/Library/Caches/ms-playwright\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read-metadata (literal \"/Users/owner/Library/Caches\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read-metadata (literal \"/Users/owner/Library\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read* (subpath \"/Users/owner/.agentic-workflow/cache/bin\"))", lines, StringComparer.Ordinal);
        Assert.Contains("(allow file-read-metadata (literal \"/Users/owner/.agentic-workflow/cache\"))", lines, StringComparer.Ordinal);
        Assert.DoesNotContain(lines, l => l.StartsWith("(allow file-read-data", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Process_profiles_do_not_open_msbuild_or_mtp_tmp_pipes()
    {
        var lines = Lines(SeatbeltProfile.RenderProcess(ProcessPlan(new PlanGroup("github", ["api.github.com"])), Req.RunArea));

        Assert.DoesNotContain(lines, l => l.Contains("MSBuild", StringComparison.Ordinal));
        Assert.Equal(6, lines.Count(l => l.Contains("unix-socket", StringComparison.Ordinal) && !l.StartsWith(';')));
    }
}
