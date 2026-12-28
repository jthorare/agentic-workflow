using System.Text;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>The Seatbelt form of the plan (sandbox spec §3.1, SB-9a): real paths only, HOME as a folder of links, denies before the entries they cover.</summary>
public sealed class SandboxPlanSeatbeltTests
{
    private const string RunTmp = Req.RunArea + "/tmp";
    private const string ShortTmp = "/private/tmp/aw-aaaaaaaa";   // the launch id of Req.WriteScope is LCH- and 32 a's
    private static readonly string _session = Req.SindriHome + "-sessions/" + Req.WriteScope.Launch.Value;
    private const string RunHome = Req.RunArea + "/home";

    private static SandboxPlan Build(SandboxRequest request, SandboxMechanism mechanism = SandboxMechanism.Seatbelt)
    {
        var result = SandboxPlanner.Build(mechanism, request);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static string? Env(SandboxPlan plan, string name) => plan.Environment.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal))?.Value;

    private static int IndexOf(SandboxPlan plan, string path, PlanMountKind kind) =>
        plan.Mounts.ToList().FindLastIndex(m => string.Equals(m.Path, path, StringComparison.Ordinal) && m.Kind == kind);

    [Fact, Trait("Lane", "unit")]
    public void A_seatbelt_plan_has_no_remapped_entry_except_links_to_real_paths()
    {
        var plan = Build(Req.WriteScope);

        Assert.All(plan.Mounts.Where(m => m.Kind != PlanMountKind.Link), m => Assert.Null(m.Source));
        var links = plan.Mounts.Where(m => m.Kind == PlanMountKind.Link).ToList();
        Assert.NotEmpty(links);
        Assert.All(links, l => Assert.StartsWith("/", l.Source, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_seatbelt_plan_points_the_hook_write_folders_at_the_run_areas_spool()
    {
        var plan = Build(Req.WriteScope);

        Assert.Equal(Req.RunArea + "/spool/logs", Env(plan, "AW_LOG_DIR"));
        Assert.Equal(Req.RunArea + "/spool/probe", Env(plan, "AW_PROBE_DIR"));
        Assert.Equal(Req.RunArea + "/spool/digests", Env(plan, "AW_DIGEST_DIR"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_seatbelt_plan_keeps_the_runs_own_paths_when_they_lie_under_tmp()
    {
        const string state = "/tmp/box/state";
        const string sindriHome = state + "/sindri-app";
        const string area = sindriHome + "/workflow/areas/run-1";
        var plan = Build(Req.WriteScope with
        {
            Host = Req.Host with { StateDir = state, SindriHome = sindriHome, CsBinDir = state + "/bin/cs/20261025T101500-ab12cd3" },
            Paths = Req.WriteScope.Paths with { RunArea = area, RunDirectory = sindriHome + "/workflow/runs/x/s/1" },
            Login = null,
        });

        var protectedFolder = Assert.Single(plan.Mounts, m => m.Path.EndsWith("/agent-files", StringComparison.Ordinal)).Path;
        Assert.Equal(area + "/agent-files", protectedFolder);
        Assert.Equal(protectedFolder, PolicyFiles.FolderFor(plan, "unused"));
        Assert.Equal(area, RunAreaPreparer.RunAreaOf(plan));
        Assert.Equal(area + "/spool/logs", Env(plan, "AW_LOG_DIR"));
        Assert.Equal(ShortTmp, Env(plan, "TMPDIR"));
        Assert.DoesNotContain(plan.Environment, e => e.Value?.Contains(ShortTmp + "/box", StringComparison.Ordinal) == true);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_bubblewrap_plan_leaves_the_hook_folders_to_their_defaults()
    {
        var plan = Build(Req.WriteScope, SandboxMechanism.Bubblewrap);

        Assert.Null(Env(plan, "AW_LOG_DIR"));
        Assert.Null(Env(plan, "AW_PROBE_DIR"));
        Assert.Null(Env(plan, "AW_DIGEST_DIR"));
    }

    // Issue 6230: Claude Code makes its own temp folder under /tmp/claude-<uid> before each command, whatever TMPDIR says.
    [Fact, Trait("Lane", "unit")]
    public void A_seatbelt_plan_points_claude_codes_temp_folder_at_the_launchs_own()
    {
        var plan = Build(Req.WriteScope);

        Assert.Equal(ShortTmp, Env(plan, "CLAUDE_CODE_TMPDIR"));
        var exec = LaunchId.From("LCH-" + new string('e', 32));
        var again = plan.ForExec(exec, "/home/owner/.agentic-workflow/sindri-app/workflow/areas/exec", "/run/user/1000/sindri/eeee").Value;
        Assert.Equal(SandboxPaths.SeatbeltTemp(exec), Env(again, "CLAUDE_CODE_TMPDIR"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_bubblewrap_plan_leaves_claude_codes_temp_folder_alone() =>
        Assert.Null(Env(Build(Req.WriteScope, SandboxMechanism.Bubblewrap), "CLAUDE_CODE_TMPDIR"));   // /tmp is the Step's own there

    [Fact, Trait("Lane", "unit")]
    public void A_seatbelt_plan_has_no_device_proc_run_or_net_entries()
    {
        var plan = Build(Req.WriteScope);

        Assert.DoesNotContain(plan.Mounts, m => m.Kind is PlanMountKind.Dev or PlanMountKind.Proc or PlanMountKind.Tmpfs);
        Assert.DoesNotContain(plan.Mounts, m => string.Equals(m.Path, "/run/sindri/net", StringComparison.Ordinal));   // a Deny under /run (the always-denied sockets) stays: harmless on a Mac
    }

    [Fact, Trait("Lane", "unit")]
    public void Tmp_becomes_the_launchs_short_temp_directory_in_the_mounts_and_the_environment()
    {
        var plan = Build(Req.WriteScope);

        Assert.Equal(PlanMountKind.PerLaunchDir, plan.Mounts.Last(m => m.Path == ShortTmp).Kind);
        Assert.DoesNotContain(plan.Mounts, m => string.Equals(m.Path, "/tmp", StringComparison.Ordinal));
        Assert.Equal(ShortTmp, Env(plan, "TMPDIR"));
        Assert.Equal(ShortTmp + "/zsh", Env(plan, "TMPPREFIX"));
        Assert.Equal(ShortTmp + "/dotnet-home", Env(plan, "DOTNET_CLI_HOME"));
        Assert.Equal(ShortTmp + "/nuget-http", Env(plan, "NUGET_HTTP_CACHE_PATH"));
        Assert.Equal(ShortTmp + "/npm-logs", Env(plan, "npm_config_logs_dir"));
        Assert.DoesNotContain(plan.Environment, e => e.Value is { } v && (string.Equals(v, "/tmp", StringComparison.Ordinal) || v.StartsWith("/tmp/", StringComparison.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Bubblewrap_keeps_tmp_and_home_as_they_were()
    {
        var plan = Build(Req.WriteScope, SandboxMechanism.Bubblewrap);

        Assert.Equal("/tmp", Env(plan, "TMPDIR"));
        Assert.Equal("/tmp/zsh", Env(plan, "TMPPREFIX"));
        Assert.Equal(Req.Home, Env(plan, "HOME"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Home_is_a_per_launch_folder_with_the_real_state_directory_named()
    {
        var plan = Build(Req.WriteScope);

        Assert.Equal(RunHome, Env(plan, "HOME"));
        Assert.Equal(PlanMountKind.PerLaunchDir, plan.Mounts.Last(m => m.Path == RunHome).Kind);
        Assert.Equal(Req.StateDir, Env(plan, "AW_STATE_DIR"));   // the hooks default to $HOME/.agentic-workflow
        Assert.Equal(Req.Home + "/.nuget/packages", Env(plan, "NUGET_PACKAGES"));
        Assert.Equal(Req.Home + "/.dotnet", Env(plan, "DOTNET_ROOT"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_profile_declared_home_entry_is_a_link_in_the_run_home_and_a_rule_on_the_real_path()
    {
        var settings = new SandboxSettings(Fs: new SandboxFs(HomeAllow: [new HomeAllowEntry(".venv", MountMode.ReadWrite)]));
        var plan = Build(Req.WriteScope with { Settings = settings });

        var link = plan.Mounts.Single(m => m.Kind == PlanMountKind.Link && m.Path == RunHome + "/.venv");
        Assert.Equal(Req.Home + "/.venv", link.Source);
        Assert.Equal(PlanMountKind.ReadWrite, plan.Mounts.Last(m => m.Path == Req.Home + "/.venv" && m.Kind != PlanMountKind.Link).Kind);
        Assert.Contains(plan.Mounts, m => m.Kind == PlanMountKind.Link && m.Path == RunHome + "/.local/bin" && m.Source == Req.Home + "/.local/bin");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_real_home_and_sindris_home_are_denied_before_their_allowed_entries()
    {
        var plan = Build(Req.WriteScope);

        var homeDeny = IndexOf(plan, Req.Home, PlanMountKind.Deny);
        Assert.True(homeDeny >= 0);
        Assert.True(IndexOf(plan, Req.Home + "/.local/bin", PlanMountKind.ReadOnly) > homeDeny);
        var sindriDeny = IndexOf(plan, Req.SindriHome, PlanMountKind.Deny);
        Assert.True(sindriDeny >= 0);
        Assert.True(IndexOf(plan, Req.SindriHome + "/launches", PlanMountKind.ReadWrite) > sindriDeny);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_process_group_files_folder_is_writable_after_the_sindri_home_deny()
    {
        var plan = Build(Req.WriteScope);

        Assert.True(IndexOf(plan, Req.SindriHome + "/launch/pgroups", PlanMountKind.ReadWrite) > IndexOf(plan, Req.SindriHome, PlanMountKind.Deny));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_run_areas_own_folders_come_back_after_the_deny_that_covers_them()
    {
        var plan = Build(Req.WriteScope);
        var lastCoveringDeny = plan.Mounts.ToList().FindLastIndex(m => m.Kind == PlanMountKind.Deny && (Req.RunArea + "/").StartsWith(m.Path + "/", StringComparison.Ordinal));

        Assert.True(IndexOf(plan, RunHome, PlanMountKind.PerLaunchDir) > lastCoveringDeny);
        Assert.True(IndexOf(plan, Req.RunArea + "/spool/logs", PlanMountKind.PerLaunchDir) > lastCoveringDeny);
        Assert.True(IndexOf(plan, SandboxPaths.SeatbeltTemp(plan.Launch), PlanMountKind.PerLaunchDir) >= 0);   // the scratch is outside the run area now, under no deny
    }

    [Fact, Trait("Lane", "unit")]
    public void The_session_homes_control_file_is_a_link_to_the_real_endpoint_file()
    {
        var plan = Build(Req.WriteScope);
        var session = Req.SindriHome + "-sessions/" + Req.WriteScope.Launch.Value;

        var link = plan.Mounts.Single(m => m.Kind == PlanMountKind.Link && m.Path == session + "/control.json");
        Assert.Equal(Req.SindriHome + "/control.json", link.Source);
        Assert.Equal(PlanMountKind.ReadOnly, plan.Mounts.Last(m => m.Path == Req.SindriHome + "/control.json" && m.Kind != PlanMountKind.Link).Kind);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_owner_copy_transcripts_are_a_link_in_the_config_directory_and_a_rule_on_the_owners_folder()
    {
        var plan = Build(Req.WriteScope);
        var config = Req.RunArea + "/login";
        var real = $"{Req.Home}/.claude/projects/{ProjectKey.For(Req.Worktree)}";

        Assert.Equal(config, Env(plan, "CLAUDE_CONFIG_DIR"));
        var link = plan.Mounts.Single(m => m.Kind == PlanMountKind.Link && m.Path.StartsWith(config + "/projects/", StringComparison.Ordinal));
        Assert.Equal(real, link.Source);
        Assert.Equal(PlanMountKind.ReadWrite, plan.Mounts.Last(m => m.Path == real && m.Kind != PlanMountKind.Link).Kind);
        Assert.Equal(PlanMountKind.ReadOnly, plan.Mounts.Last(m => m.Path == real + "/memory").Kind);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_installed_binaries_link_stays_where_the_wrappers_exec()
    {
        var plan = Build(Req.WriteScope);

        var current = plan.Mounts.Single(m => m.Path == Req.StateDir + "/bin/cs/current");
        Assert.Equal(PlanMountKind.ReadOnly, current.Kind);
        Assert.Null(current.Source);
        Assert.Contains(plan.Mounts, m => m.Path == Req.CsBinDir && m.Kind == PlanMountKind.ReadOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_a_seatbelt_plan_has_the_agents_files_folder()
    {
        var folder = Req.RunArea + "/agent-files";

        Assert.Equal(PlanMountKind.ReadOnly, Assert.Single(Build(Req.WriteScope).Mounts, m => m.Path == folder).Kind);
        Assert.DoesNotContain(Build(Req.WriteScope, SandboxMechanism.Bubblewrap).Mounts, m => m.Path == folder);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_owners_denies_stay_the_last_entries()
    {
        var plan = Build(Req.WriteScope with { ExtraDeny = [Req.Worktree + "/secrets"] });

        Assert.Equal(new PlanMount(Req.Worktree + "/secrets", PlanMountKind.Deny, Reason: "blocked by the line's capability policy"), plan.Mounts[^1]);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_inner_sandbox_is_off_on_seatbelt_whatever_the_profile_says()
    {
        var plan = Build(Req.WriteScope with { Settings = new SandboxSettings(Inner: InnerSandbox.On) });

        Assert.Equal(InnerSandbox.Off, plan.Inner);
        Assert.Equal(InnerSandbox.On, Build(Req.WriteScope with { Settings = new SandboxSettings(Inner: InnerSandbox.On) }, SandboxMechanism.Bubblewrap).Inner);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_same_request_hashes_the_same_on_seatbelt_and_differs_from_bubblewrap()
    {
        Assert.Equal(Build(Req.WriteScope).PlanHash, Build(Req.WriteScope).PlanHash, StringComparer.Ordinal);
        Assert.NotEqual(Build(Req.WriteScope).PlanHash, Build(Req.WriteScope, SandboxMechanism.Bubblewrap).PlanHash, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_bubblewrap_plan_is_the_pass_through_plan_and_has_no_link()
    {
        var bubblewrap = Build(Req.WriteScope, SandboxMechanism.Bubblewrap);
        var passThrough = Build(Req.WriteScope, SandboxMechanism.PassThrough);

        Assert.True(passThrough.Mounts.SequenceEqual(bubblewrap.Mounts));
        Assert.True(passThrough.Environment.SequenceEqual(bubblewrap.Environment));
        Assert.DoesNotContain(bubblewrap.Mounts, m => m.Kind == PlanMountKind.Link);
        Assert.Contains(bubblewrap.Mounts, m => m.Kind == PlanMountKind.Tmpfs && m.Path == Req.Home);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_attended_seatbelt_plan_builds_the_same_way()
    {
        var plan = Build(Req.Attended);

        Assert.Equal(RunHome, Env(plan, "HOME"));
        Assert.Equal(InnerSandbox.Off, plan.Inner);
    }

    private static SandboxPlan WithHomeEntry() =>
        Build(Req.WriteScope with { Settings = new SandboxSettings(Fs: new SandboxFs(HomeAllow: [new HomeAllowEntry(".venv", MountMode.ReadWrite)])) });

    [Fact, Trait("Lane", "unit")]
    public void Explain_follows_a_tilde_path_through_the_run_homes_links()
    {
        var text = SandboxPlanRenderer.Explain(WithHomeEntry(), "~/.venv/bin/python");

        Assert.Contains(Req.Home + "/.venv/bin/python is writable", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Explain_says_the_real_home_is_denied_for_an_absolute_path_no_entry_re_allows()
    {
        var text = SandboxPlanRenderer.Explain(WithHomeEntry(), Req.Home + "/.ssh/id_ed25519");

        Assert.Contains("is blocked: on macOS the real home is denied; only the entries listed here are allowed.", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Explain_says_a_tilde_path_no_link_covers_is_not_in_the_launchs_own_home()
    {
        var text = SandboxPlanRenderer.Explain(WithHomeEntry(), "~/.ssh/id_ed25519");

        Assert.Contains(Req.RunArea + "/home/.ssh/id_ed25519 is not bound in the sandbox home, so it does not exist for this session", text, StringComparison.Ordinal);
        Assert.Contains("homeAllow", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Show_leaves_out_the_home_size_on_seatbelt_and_keeps_it_on_bubblewrap()
    {
        Assert.DoesNotContain(", home ", SandboxPlanRenderer.Show(Build(Req.WriteScope)), StringComparison.Ordinal);
        Assert.DoesNotContain(", home ", SandboxPlanRenderer.Lead(Build(Req.WriteScope)), StringComparison.Ordinal);
        Assert.Contains(", home 256MiB", SandboxPlanRenderer.Show(Build(Req.WriteScope, SandboxMechanism.Bubblewrap)), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_memory_folder_inside_a_linked_transcripts_folder_gets_no_link_of_its_own()
    {
        var plan = Build(Req.WriteScope);
        var projects = Req.Home + "/.claude/projects/";

        Assert.DoesNotContain(plan.Mounts, m => m.Kind == PlanMountKind.Link && string.Equals(m.Path, m.Source, StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Mounts, m => m.Kind == PlanMountKind.Link && m.Path.StartsWith(projects, StringComparison.Ordinal));
        Assert.All(plan.Mounts.Where(m => m.Kind == PlanMountKind.Link), l => Assert.True(l.Path.StartsWith(Req.RunArea + "/", StringComparison.Ordinal) || l.Path.StartsWith(_session + "/", StringComparison.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_first_home_entry_gets_its_link()
    {
        var link = Build(Req.WriteScope).Mounts.Single(m => m.Kind == PlanMountKind.Link && m.Path == RunHome + "/.dotnet");

        Assert.Equal(Req.Home + "/.dotnet", link.Source);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Req.Home + "/.claude/projects/k/memory", Req.Home + "/.claude/projects/k/memory")]
    [InlineData(Req.Home + "/.claude", Req.Home + "/.claude-elsewhere")]
    [InlineData(Req.StateDir + "/judge", Req.Home + "/.judge")]
    public void A_link_that_replaces_its_own_target_or_sits_outside_the_run_area_is_refused(string path, string source)
    {
        var plan = Build(Req.WriteScope);
        var bad = plan with { Mounts = [.. plan.Mounts, new PlanMount(path, PlanMountKind.Link, source)] };

        var error = SeatbeltPlan.Check(bad, Req.RunArea, _session);

        Assert.NotNull(error);
        Assert.Equal(SindriErrors.LaunchSelfCheckFailed.Code, error.Code);
        Assert.Null(SeatbeltPlan.Check(plan, Req.RunArea, _session));
    }

    [Fact, Trait("Lane", "unit")]
    public void On_a_mac_shaped_request_the_pipe_path_under_tmpdir_fits_a_unix_socket_and_the_run_areas_tmp_would_not()
    {
        var launch = LaunchId.From("LCH-0123456789abcdef0123456789abcdef");
        var plan = Build(Req.WriteScope with { Launch = launch });
        const string MacArea = "/Users/joi/.agentic-workflow/sindri-app/workflow/areas/LCH-0123456789abcdef0123456789abcdef";   // where a real Mac run area sits

        const string Pipe = "/CoreFxPipe_0123456789abcdef0123456789abcdef";   // .NET's name under TMPDIR: CoreFxPipe_ and a 32-char name
        Assert.Equal(SandboxPaths.SeatbeltTemp(launch), Env(plan, "TMPDIR"));
        Assert.True(Encoding.UTF8.GetByteCount(Env(plan, "TMPDIR") + Pipe) < 104);
        Assert.True(Encoding.UTF8.GetByteCount(MacArea + "/tmp" + Pipe) >= 104);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_bubblewrap_plan_still_sets_tmpdir_to_slash_tmp()
    {
        var plan = Build(Req.WriteScope, SandboxMechanism.Bubblewrap);

        Assert.Equal("/tmp", Env(plan, "TMPDIR"));
        Assert.Equal("/tmp/zsh", Env(plan, "TMPPREFIX"));
        Assert.Contains(plan.Mounts, m => m.Path == "/tmp" && m.Kind == PlanMountKind.ReadWrite && m.Source == RunTmp);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_antigravity_login_links_run_home_dot_gemini_to_the_staged_login_directory()
    {
        const string StagedLogin = Req.SindriHome + "/launches/LCH-0123456789abcdef0123456789abcdef/login";
        var login = new Core.Sandbox.Credentials.PreparedLogin(
            ModelLoginSource.OwnerCopy,
            [new Core.Sandbox.Credentials.LoginMount(StagedLogin, Req.Home + "/.gemini", MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal),
            [Req.Home + "/.gemini"],
            new Core.Sandbox.Credentials.LoginHandle(StagedLogin));
        var plan = Build(Req.WriteScope with { Target = AgentId.From("antigravity"), Login = login });

        var link = Assert.Single(plan.Mounts, m => m.Kind == PlanMountKind.Link && m.Path == RunHome + "/.gemini");
        Assert.Equal(StagedLogin, link.Source);
        Assert.True(IndexOf(plan, StagedLogin, PlanMountKind.ReadWrite) > IndexOf(plan, Req.SindriHome, PlanMountKind.Deny));
        Assert.Null(SeatbeltPlan.Check(plan, Req.RunArea, _session));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_codex_owner_copy_login_links_owner_entries_into_the_staged_login_directory_and_passes_seatbelt_check()
    {
        var launch = Req.WriteScope.Launch;
        var stagedLogin = $"{Req.SindriHome}/launches/{launch.Value}/login";
        const string CodexHome = Req.Home + "/.codex";
        const string CodexRun = Req.Home + "/.codex-run";
        var login = new Core.Sandbox.Credentials.PreparedLogin(
            ModelLoginSource.OwnerCopy,
            [
                new Core.Sandbox.Credentials.LoginMount(CodexHome, CodexHome, MountMode.ReadOnly),
                new Core.Sandbox.Credentials.LoginMount(stagedLogin, CodexRun, MountMode.ReadWrite),
                new Core.Sandbox.Credentials.LoginMount(CodexHome + "/.DS_Store", CodexRun + "/.DS_Store", MountMode.ReadOnly),
                new Core.Sandbox.Credentials.LoginMount(CodexHome + "/config.toml", CodexRun + "/config.toml", MountMode.ReadOnly),
            ],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["CODEX_HOME"] = CodexRun },
            [CodexRun],
            new Core.Sandbox.Credentials.LoginHandle(stagedLogin));
        var plan = Build(Req.WriteScope with { Target = AgentId.From("codex"), Login = login });

        Assert.Equal(stagedLogin, Env(plan, "CODEX_HOME"));
        var dsStoreLink = Assert.Single(plan.Mounts, m => m.Kind == PlanMountKind.Link && m.Path == stagedLogin + "/.DS_Store");
        Assert.Equal(CodexHome + "/.DS_Store", dsStoreLink.Source);
        var configLink = Assert.Single(plan.Mounts, m => m.Kind == PlanMountKind.Link && m.Path == stagedLogin + "/config.toml");
        Assert.Equal(CodexHome + "/config.toml", configLink.Source);
        var stateHooks = Assert.Single(plan.Mounts, m => m.Path == Req.StateDir + "/hooks");
        Assert.Equal(PlanMountKind.ReadOnly, stateHooks.Kind);
        Assert.True(stateHooks.Optional);
        Assert.True(IndexOf(plan, Req.StateDir + "/hooks", PlanMountKind.ReadOnly) > IndexOf(plan, Req.StateDir, PlanMountKind.Deny));
        Assert.Contains($"(allow file-read* (subpath \"{Req.StateDir}/hooks\"))", SeatbeltProfile.Render(plan, Req.RunArea), StringComparison.Ordinal);
        Assert.Null(SeatbeltPlan.Check(plan, Req.RunArea, _session, stagedLogin));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_link_inside_a_foreign_launch_login_directory_is_still_refused()
    {
        var stagedLogin = $"{Req.SindriHome}/launches/{Req.WriteScope.Launch.Value}/login";
        var otherLogin = Req.SindriHome + "/launches/LCH-fedcba9876543210fedcba9876543210/login";
        var plan = Build(Req.WriteScope);
        var bad = plan with { Mounts = [.. plan.Mounts, new PlanMount(otherLogin + "/config.toml", PlanMountKind.Link, Req.Home + "/.codex/config.toml")] };

        var error = SeatbeltPlan.Check(bad, Req.RunArea, _session, stagedLogin);

        Assert.NotNull(error);
        Assert.Equal(SindriErrors.LaunchSelfCheckFailed.Code, error.Code);
    }
}
