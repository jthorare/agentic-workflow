using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Sandbox.Resources;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Sandbox;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Aw.Sindri.Tests.Sandbox.Egress;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>The sandbox step's launch parts: the plan request from the launch, the login and the learn history; the egress and its release.</summary>
[Lane(TestLane.Unit)]
public sealed class SandboxLaunchStagesTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeAgentTokenSource _tokens = new(Results.Success(new AgentToken("ghs_first", KnownInstants.Epoch.AddHours(1))));
    private readonly StubInputs _inputs;
    private readonly TempDirectory _temp = new();
    private readonly FakeModelCredentialSource _login = new FakeModelCredentialSource(ModelLoginSource.OwnerCopy).With(AgentId.From("claude-code"), LoginState.Ready);

    private SandboxLaunchStages Make(params IModelCredentialSource[] logins) =>
        new(new NoProfile(), new EmptyLearn(), logins.Length == 0 ? [_login] : logins, _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock));

    private SandboxLaunchStages MakeWith(GithubCredentials github) =>
        new(new GithubProfile(github), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock));

    public SandboxLaunchStagesTests()
    {
        _inputs = new StubInputs(_temp.Path);
    }

    private string Home => Path.Combine(_temp.Path, "home");

    public void Dispose() => _temp.Dispose();

    private LaunchSandboxRegistry Registry() =>
        new(new EgressService(new FakeEgressResolver(new Dictionary<string, System.Net.IPAddress[]>(StringComparer.Ordinal)), new FakeEgressDialer(), static _ => "/nonexistent/socat", Path.Combine(_temp.Path, "run")));

    // why: the planner refuses a Step with no policy, so the tests that build a plan use one
    private static LaunchRequest PlannedStep() =>
        A.LaunchRequest().InDirectory("/work/web").Unattended(new StepArgs(Model: null, Policy: new StepPolicy([], StepPermissionMode.ReadOnly, WritablePath: null), Ref: new StepRef("build", "agent"))).OnInstance(InstanceAddress.From("ITM-1/spec/1"), RunToken.For(1, 1)).Build();

    private static LaunchRequest Step() =>
        A.LaunchRequest().InDirectory("/work/web").Unattended(new StepArgs(Model: null, Policy: null, Ref: new StepRef("build", "agent"))).OnInstance(InstanceAddress.From("ITM-1/spec/1"), RunToken.For(1, 1)).Build();   // a real Step: an instance address with slashes and a run token

    // why: every end of a launch (done, failed, stopped) goes through this one release; after a restart the plan is forgotten
    [Fact]
    public async Task Release_releases_the_launchs_sign_in_copy_also_after_a_restart()
    {
        var launch = A.FirstLaunchId;

        await Make().Release(launch, CancellationToken.None);

        Assert.Equal(_inputs.Host().SindriHome + "/launches/" + launch.Value + "/login", Assert.Single(_login.Released).Value);
    }

    [Fact]
    public async Task Request_names_the_launch_paths_net_host_login_and_learn_history()
    {
        var request = Step();

        var built = await Make().Request(request, chosenSession: null, CancellationToken.None);

        Expect.True(built.IsSuccess);
        var r = built.Value;
        Expect.Equal(request.Launch, r.Launch);
        Expect.Equal(SandboxRequests.SindriHome + "/launch/areas/" + request.Launch.Value, r.Paths.RunArea);
        Expect.Equal(SandboxRequests.SindriHome + "/workflow/runs/WFI-1/build/" + request.Launch.Value, r.Paths.RunDirectory);
        Expect.Equal("/net/" + request.Launch.Value, r.Net.NetDir);
        Expect.Equal(7480, r.Net.SindriPort);
        Expect.True(!r.Attended && r.Login is { Source: ModelLoginSource.OwnerCopy });
        Expect.Equal("sindri/" + WorkflowInstanceId.Of(InstanceAddress.From("ITM-1/spec/1")).Value + "/1", r.RunNamespace);   // the instance id, never the address with its slashes
        Expect.True(r.Learn is { } learn && learn.Now == _clock.GetUtcNow());
        Expect.Equal("web", r.Repo.Value);   // no profile repo: the directory's name
    }

    [Fact]
    public async Task Request_passes_the_Steps_timeout_and_a_plain_Step_keeps_the_longMax_cap()
    {
        var request = Step() with { StepTimeout = TimeSpan.FromHours(48) };

        var built = await MakeWith(GithubCredentials.None).Request(request, chosenSession: null, CancellationToken.None);

        Expect.True(built.IsSuccess);
        Expect.Equal(TimeSpan.FromHours(48), built.Value.StepTimeout);
        Expect.Equal(TimeSpan.FromHours(2), built.Value.LongMax);   // workflow.steps.longMax, default 2h
    }

    [Fact]
    public async Task A_skill_launch_skips_the_longMax_cap_so_a_48h_state_timeout_plans_a_48h_wall_plus_grace()
    {
        var request = Step() with { StepTimeout = TimeSpan.FromHours(48), Skill = new SkillLaunch("review", SkillTarget.ClaudeCode, SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "42" }) };

        var built = await MakeWith(GithubCredentials.None).Request(request, chosenSession: null, CancellationToken.None);

        Expect.True(built.IsSuccess);
        Expect.Equal(TimeSpan.FromHours(48), built.Value.StepTimeout);
        Expect.True(built.Value.LongMax is null);   // the state timeout is the only bound (RCP-SKILL-001)
        var limits = LimitsResolver.Resolve(new LimitsInput(Limits: null, AttendedSettings: null, Attended: false, built.Value.StepTimeout, built.Value.LongMax, RamBytes: 32L * 1024 * 1024 * 1024, Cores: 8));
        Expect.Equal(TimeSpan.FromHours(48) + limits.WallGrace, limits.Wall);
    }

    private static LaunchRequest SkillStep(Dictionary<string, string> inputs) =>
        PlannedStep() with { Skill = new SkillLaunch("review", SkillTarget.ClaudeCode, SkillFixtures.Review, inputs) };

    private async Task<SandboxPlan> PlanOf(LaunchRequest request)
    {
        var asked = (await Make().Request(request, chosenSession: null, CancellationToken.None)).Value;
        return SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked).Value;
    }

    [Fact]
    public async Task A_node_launch_carries_the_workflows_resource_mounts_and_limits_into_the_plan()
    {
        var task = new AgentTask("brief", new Dictionary<string, string>(StringComparer.Ordinal), [], ResourceMounts: [new ResourceMount("resources", SandboxRequests.SindriHome + "/resources/workflow/web")], ResourceLimits: new ResourceLimitOverride(Memory: "1GiB"));

        var plan = await PlanOf(PlannedStep() with { Task = task });

        Expect.True(plan.Mounts.Any(m => m.Kind == PlanMountKind.State && string.Equals(m.Path, SandboxRequests.SindriHome + "/resources/workflow/web", StringComparison.Ordinal)));   // rw State mount
        Expect.Equal(1024L * 1024 * 1024, plan.Limits.MemoryMaxBytes);   // the declared size, under the box's and the profile's
    }

    private async Task<string> ResourceLines(string memory)
    {
        var mount = new ResourceMount("resources", SandboxRequests.SindriHome + "/resources/workflow/web");
        var task = new AgentTask("brief", new Dictionary<string, string>(StringComparer.Ordinal), [], ResourceMounts: [mount], ResourceLimits: new ResourceLimitOverride(Memory: memory));
        var shown = SandboxPlanRenderer.Show(await PlanOf(PlannedStep() with { Task = task }));
        var lines = shown.Split('\n').Where(l => l.Contains("(resource)", StringComparison.Ordinal) || l.StartsWith("  memory ", StringComparison.Ordinal));
        return string.Join('\n', lines) + "\n";
    }

    private static void MatchPlan(string text, string golden) => Golden.Match(text, typeof(SandboxLaunchStagesTests).Assembly, "Sandbox/Plan/Golden/" + golden, Normalization.None);

    [Fact]
    public async Task The_shown_plan_of_a_node_launch_has_the_rw_resource_mount_and_the_declared_memory() =>
        MatchPlan(await ResourceLines("1GiB"), "launch-resources-declared.txt");   // #2532

    [Fact]
    public async Task The_shown_plan_of_a_node_launch_clamps_a_declared_memory_above_the_boxs_to_the_box() =>
        MatchPlan(await ResourceLines("64GiB"), "launch-resources-clamped.txt");   // #2532: the 32 GiB box sizes a run at 6.4GiB

    [Fact]
    public async Task A_skill_launch_with_a_pr_input_sets_the_branch_the_host_fetched_the_PR_head_to_inside_the_sandbox()
    {
        var request = SkillStep(new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "2148" });
        var branch = PrReference.BranchOf(WorkflowInstanceId.Of(request.Instance!.Value), request.Run!.Value.Number);

        var plan = await PlanOf(request);
        var argv = BubblewrapArgv.Build(plan, new FakeHostPaths(), secretsFd: false).ToList();

        Expect.Equal(branch, plan.Environment.Single(e => string.Equals(e.Name, PrReference.BranchVariable, StringComparison.Ordinal)).Value);
        Expect.True(argv.Zip(argv.Skip(1), argv.Skip(2)).Any(t => t is ("--setenv", var name, var value) && string.Equals(name, PrReference.BranchVariable, StringComparison.Ordinal) && string.Equals(value, branch, StringComparison.Ordinal)));   // the real bubblewrap argv, after --clearenv
    }

    [Fact]
    public async Task A_skill_launch_without_a_pr_input_gets_no_PR_variable_and_the_same_environment_names_as_before()
    {
        var plan = await PlanOf(SkillStep(new Dictionary<string, string>(StringComparer.Ordinal)));
        var plain = await PlanOf(PlannedStep());

        Expect.True(plan.Environment.All(e => !string.Equals(e.Name, PrReference.BranchVariable, StringComparison.Ordinal)));
        string[] skillVariables = ["AW_RESULT", "AW_RESULT_SKILL", "AW_RESULT_FILE", "AW_DIR"];
        Expect.True(plan.Environment.Select(e => e.Name).Order(StringComparer.Ordinal).SequenceEqual(plain.Environment.Select(e => e.Name).Concat(skillVariables).Order(StringComparer.Ordinal), StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_pushing_graph_run_skill_with_a_PR_head_branch_exposes_PR_env_and_allows_pushing_that_branch_only()
    {
        var address = NodeRunAddress.Of(Core.Graph.Ids.WorkflowRunId.From("champion@3:1"), Core.Graph.Ids.NodeId.From("champion"));
        var worktree = "/work/web/.claude/worktrees/wf-champion-1";
        var prSkill = SkillFixtures.Review with { Name = "pr-champion", Pushes = true };
        var request = PlannedStep() with
        {
            Instance = null,
            Run = null,
            Worktree = worktree,
            Node = address,
            GithubPushApproved = true,
            PrHeadBranch = "wf/stage-in-progress-build/2-1-build/work",
            Step = PlannedStep().Step! with { Policy = new StepPolicy([], StepPermissionMode.Default, worktree, Github: GithubCredentials.AgentApp) },
            Skill = new SkillLaunch("prChampion", SkillTarget.ClaudeCode, prSkill, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "5714" }),
        };

        var stages = MakeWith(GithubCredentials.AgentApp);
        var asked = (await stages.Request(request, chosenSession: null, CancellationToken.None)).Value;
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked).Value;

        Expect.Equal(address.RefNamespace + "/pr", plan.Environment.Single(e => string.Equals(e.Name, PrReference.BranchVariable, StringComparison.Ordinal)).Value);
        Expect.Equal("wf/stage-in-progress-build/2-1-build/work", plan.Environment.Single(e => string.Equals(e.Name, PrReference.HeadBranchVariable, StringComparison.Ordinal)).Value);
        Expect.Equal("wf/stage-in-progress-build/2-1-build/work", plan.AllowedPushBranch);

        var mainAsked = (await stages.Request(request with { PrHeadBranch = "main" }, chosenSession: null, CancellationToken.None)).Value;
        var mainPlan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, mainAsked).Value;
        Expect.True(mainPlan.AllowedPushBranch is null);
        Expect.True(mainPlan.Environment.All(e => !string.Equals(e.Name, PrReference.HeadBranchVariable, StringComparison.Ordinal)));

        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task Request_refuses_an_agent_app_Step_with_the_token_code_when_the_mint_fails()
    {
        _tokens.Then(SandboxRefusal.For(SindriErrors.LaunchGitHubTokenFailed, SandboxReasons.NoKey));

        var built = await MakeWith(GithubCredentials.AgentApp).Request(Step(), chosenSession: null, CancellationToken.None);

        Expect.True(built.IsError && string.Equals(built.Error.Code, SindriErrors.LaunchGitHubTokenFailed.Code, StringComparison.Ordinal));
        Expect.Equal(SandboxReasons.NoKey, built.Error.Extensions!.Single(e => e.Key == "reason").Value.GetString());
    }

    [Fact]
    public async Task WritePolicy_puts_the_agent_app_token_in_a_0600_file_in_a_0700_folder_of_the_session_home()
    {
        var stages = MakeWith(GithubCredentials.AgentApp);
        var asked = (await stages.Request(PlannedStep(), chosenSession: null, CancellationToken.None)).Value;
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked).Value;

        var written = await stages.WritePolicy(asked, plan, Home, CancellationToken.None);

        Expect.True(written.IsSuccess);
        Expect.Equal("ghs_first\n", await File.ReadAllTextAsync(SessionHomePaths.GhTokenFile(Home), Token));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Mode(SessionHomePaths.GhTokenFile(Home)));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, Mode(SessionHomePaths.GhTokenDirectory(Home)));
        Expect.Equal(1, Directory.GetFileSystemEntries(SessionHomePaths.GhTokenDirectory(Home)).Length);   // no temp file left behind
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    // Issue 6167: on macOS Claude can't be given a settings file in the session home, whose parent folder it may not examine.
    [Theory]
    [InlineData(SandboxMechanism.Seatbelt)]
    [InlineData(SandboxMechanism.Bubblewrap)]
    public async Task WritePolicy_puts_the_claude_settings_file_where_the_mechanism_lets_the_agent_reach_it(SandboxMechanism mechanism)
    {
        _inputs.Form = PolicyForm.ClaudeSettingsFile;
        var sindriHome = Path.Combine(_temp.Path, "sindri");
        _inputs.HostOverride = SandboxRequests.Host with { SindriHome = sindriHome };
        var stages = Make();
        var asked = (await stages.Request(PlannedStep(), chosenSession: null, CancellationToken.None)).Value;
        asked = asked with
        {
            Paths = asked.Paths with { RunArea = Path.Combine(sindriHome, "launch", "areas", asked.Launch.Value) },   // a folder this test can write
            Policy = new StepPolicy([], StepPermissionMode.Default, asked.Paths.Worktree),
        };
        _ = StepPolicyFile.Write(_inputs.PolicyDirectory(), asked.Launch, asked.Policy);   // the launcher's own copy, which the stages replace
        var plan = SandboxPlanner.Build(mechanism, asked).Value;

        var written = await stages.WritePolicy(asked, plan, Home, CancellationToken.None);

        Expect.True(written.IsSuccess);
        var folder = mechanism == SandboxMechanism.Seatbelt ? asked.Paths.RunArea + "/agent-files" : Home;
        Expect.Equal(Path.Combine(folder, plan.Launch.Value + ".settings.json"), written.Value.To);
        Expect.True(File.Exists(written.Value.To));
        Expect.True(StepPolicyFile.Hooked(_inputs.PolicyDirectory(), plan.Launch));   // the settings moved, and the session still reports its turns
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task The_token_is_renewed_every_45_minutes_by_renaming_a_new_file_in()
    {
        var (stages, plan) = await WriteAgentAppToken();
        _tokens.Then(Results.Success(new AgentToken("ghs_second", KnownInstants.Epoch.AddHours(2))));
        await using var old = File.OpenRead(SessionHomePaths.GhTokenFile(Home));   // the first file's inode, kept open

        _clock.Advance(TimeSpan.FromMinutes(44));
        Expect.Equal(1, _tokens.Calls);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await WaitUntil(() => File.ReadAllText(SessionHomePaths.GhTokenFile(Home)) == "ghs_second\n");

        using var oldText = new StreamReader(old);
        Expect.Equal("ghs_first\n", await oldText.ReadToEndAsync(Token));   // replaced by rename, never rewritten in place
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Mode(SessionHomePaths.GhTokenFile(Home)));
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task A_renewal_that_throws_is_said_and_retried_not_dropped()
    {
        var warnings = new List<string>();
        var (stages, plan) = await WriteAgentAppToken(warnings.Add);
        _tokens.ThrowNext = new InvalidOperationException("the keychain process did not start");
        _tokens.Then(Results.Success(new AgentToken("ghs_after_throw", KnownInstants.Epoch.AddHours(2))));

        _clock.Advance(TimeSpan.FromMinutes(45));
        await WaitUntil(() => warnings.Count == 1);
        Expect.True(warnings[0].Contains("SND-LAUNCH-018", StringComparison.Ordinal) && warnings[0].Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        await WaitUntil(() =>
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            return File.ReadAllText(SessionHomePaths.GhTokenFile(Home)) == "ghs_after_throw\n";
        });
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task A_renewal_after_the_session_home_is_gone_writes_nothing_back()
    {
        var (stages, plan) = await WriteAgentAppToken();
        _tokens.Then(Results.Success(new AgentToken("ghs_late", KnownInstants.Epoch.AddHours(2))));
        Directory.Delete(SessionHomePaths.GhTokenDirectory(Home), recursive: true);

        _clock.Advance(TimeSpan.FromMinutes(45));
        await WaitUntil(() => _tokens.Calls == 2);
        _clock.Advance(TimeSpan.FromMinutes(45));
        Expect.True(!Directory.Exists(SessionHomePaths.GhTokenDirectory(Home)));
        Expect.Equal(2, _tokens.Calls);   // a closed launch is not renewed again
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public void A_renewal_write_finds_the_token_folder_gone_and_makes_none()
    {
        var gone = Path.Combine(_temp.Path, "removed-session-home");

        Expect.True(!TokenFile.Replace(gone, "ghs_late", create: false));
        Expect.True(!Directory.Exists(gone));
    }

    [Fact]
    public async Task A_failed_renewal_keeps_the_old_token_warns_and_tries_again_in_5_minutes()
    {
        var warnings = new List<string>();
        var (stages, plan) = await WriteAgentAppToken(warnings.Add);
        _tokens.Then(SandboxRefusal.For(SindriErrors.LaunchGitHubTokenFailed, "http-401"), Results.Success(new AgentToken("ghs_retry", KnownInstants.Epoch.AddHours(2))));

        _clock.Advance(TimeSpan.FromMinutes(45));
        await WaitUntil(() => _tokens.Calls == 2);   // the first call is the Request's own mint
        await WaitUntil(() => warnings.Count == 1);
        Expect.Equal("ghs_first\n", await File.ReadAllTextAsync(SessionHomePaths.GhTokenFile(Home), Token));
        Expect.True(warnings[0].Contains("SND-LAUNCH-018", StringComparison.Ordinal) && warnings[0].Contains("http-401", StringComparison.Ordinal));

        var minutes = 0;   // the retry timer is set just after the warning, so step a minute at a time and count
        await WaitUntil(() =>
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            minutes++;
            return File.ReadAllText(SessionHomePaths.GhTokenFile(Home)) == "ghs_retry\n";
        });
        Expect.True(minutes <= 6);
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task Release_stops_the_renewals()
    {
        var (stages, plan) = await WriteAgentAppToken();

        await stages.Release(plan.Launch, CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(3));
        await Task.Delay(100, Token);

        Expect.Equal(1, _tokens.Calls);
    }

    private static LaunchRequest AgentAppSkillStep(SkillBlockManifest block, bool trial) =>
        PlannedStep() with { Skill = new SkillLaunch("skill", SkillTarget.ClaudeCode, block, new Dictionary<string, string>(StringComparer.Ordinal)) { Trial = trial } };

    [Theory]
    [InlineData(false, false)]   // a block that does not push
    [InlineData(true, true)]     // a pushing block run as a trial
    public async Task Request_mints_no_agent_token_for_a_skill_Step_that_cannot_push(bool pushingBlock, bool trial)
    {
        var block = pushingBlock ? SkillFixtures.BugFixOrchestrator : SkillFixtures.Review;

        var built = await MakeWith(GithubCredentials.AgentApp).Request(AgentAppSkillStep(block, trial), chosenSession: null, CancellationToken.None);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, built.Value).Value;

        Expect.Equal(0, _tokens.Calls);
        Expect.Equal(GithubCredentials.None, plan.Github);
        Expect.True(!plan.Network.Groups.Any(g => string.Equals(g.Name, "github", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Request_mints_the_agent_token_for_a_skill_Step_whose_block_pushes()
    {
        var stages = MakeWith(GithubCredentials.AgentApp);

        var built = await stages.Request(AgentAppSkillStep(SkillFixtures.BugFixOrchestrator, trial: false), chosenSession: null, CancellationToken.None);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, built.Value).Value;

        Expect.Equal(1, _tokens.Calls);
        Expect.Equal(GithubCredentials.AgentApp, plan.Github);
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    // A pushing skill Step carrying its ask (StepPolicy.Github) on a profile that gives no GitHub credential.
    private static LaunchRequest AskingSkillStep(bool approved)
    {
        var step = AgentAppSkillStep(SkillFixtures.BugFixOrchestrator, trial: false);
        return step with { Step = step.Step! with { Policy = new StepPolicy([], StepPermissionMode.ReadOnly, WritablePath: null, Github: GithubCredentials.AgentApp) } } with { GithubPushApproved = approved };
    }

    [Theory]
    [InlineData(true, 1, GithubCredentials.AgentApp)]
    [InlineData(false, 0, GithubCredentials.None)]   // an ask with no approval stays scrubbed
    public async Task Request_mints_and_plans_the_same_mode_for_a_Steps_ask(bool approved, int mints, GithubCredentials expected)
    {
        var stages = MakeWith(GithubCredentials.None);

        var built = await stages.Request(AskingSkillStep(approved), chosenSession: null, CancellationToken.None);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, built.Value).Value;

        Expect.Equal(mints, _tokens.Calls);
        Expect.Equal(expected, plan.Github);
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task A_trial_run_never_gets_the_token_even_with_an_approved_ask()
    {
        var step = AskingSkillStep(approved: true);
        step = step with { Skill = step.Skill! with { Trial = true } };

        var built = await MakeWith(GithubCredentials.None).Request(step, chosenSession: null, CancellationToken.None);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, built.Value).Value;

        Expect.Equal(0, _tokens.Calls);
        Expect.Equal(GithubCredentials.None, plan.Github);
    }

    [Fact]
    public async Task Profile_token_resolves_context_github_secret_writes_token_file_and_never_calls_agent_app_or_renews()
    {
        var context = System.Text.Json.JsonDocument.Parse("""{"sources":{"github":{"token":"keychain:sindri-index/github"}}}""").RootElement.Clone();
        var secrets = new StubSecretPointers(new Dictionary<string, Result<string>>(StringComparer.Ordinal) { ["keychain:sindri-index/github"] = "ghp_profile_secret_123" });
        var stages = new SandboxLaunchStages(new GithubProfile(GithubCredentials.ProfileToken, context), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock, secrets: secrets));

        var asked = await stages.Request(AskingSkillStep(approved: true), chosenSession: null, CancellationToken.None);

        Expect.True(asked.IsSuccess);
        Expect.Equal(0, _tokens.Calls);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked.Value).Value;
        Expect.Equal(GithubCredentials.ProfileToken, plan.Github);
        var written = await stages.WritePolicy(asked.Value, plan, Home, CancellationToken.None);
        Expect.True(written.IsSuccess);
        Expect.Equal("ghp_profile_secret_123\n", await File.ReadAllTextAsync(SessionHomePaths.GhTokenFile(Home), Token));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Mode(SessionHomePaths.GhTokenFile(Home)));

        // Static profile tokens must never trigger the 45-minute GitHub App renewal timer.
        _clock.Advance(TimeSpan.FromHours(2));
        await Task.Delay(50, Token);
        Expect.Equal(0, _tokens.Calls);
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task Unapproved_graph_node_gets_no_profile_token_even_when_sandbox_credentials_is_profile_token()
    {
        var context = System.Text.Json.JsonDocument.Parse("""{"sources":{"github":{"token":"keychain:sindri-index/github"}}}""").RootElement.Clone();
        var secrets = new StubSecretPointers(new Dictionary<string, Result<string>>(StringComparer.Ordinal) { ["keychain:sindri-index/github"] = "ghp_profile_secret_123" });
        var stages = new SandboxLaunchStages(new GithubProfile(GithubCredentials.ProfileToken, context), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock, secrets: secrets));
        var address = NodeRunAddress.Of(Core.Graph.Ids.WorkflowRunId.From("walk@1:1"), Core.Graph.Ids.NodeId.From("check"));
        var nodeStep = PlannedStep() with { Node = address, GithubPushApproved = false };

        var asked = await stages.Request(nodeStep, chosenSession: null, CancellationToken.None);

        Expect.True(asked.IsSuccess);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked.Value).Value;
        Expect.Equal(GithubCredentials.None, plan.Github);
        var written = await stages.WritePolicy(asked.Value, plan, Home, CancellationToken.None);
        Expect.True(written.IsSuccess);
        Expect.True(!File.Exists(SessionHomePaths.GhTokenFile(Home)));
        await stages.Release(plan.Launch, CancellationToken.None);
    }

    [Fact]
    public async Task Profile_token_refuses_with_LaunchGitHubTokenFailed_when_context_pointer_is_missing_or_unresolved()
    {
        var missingStages = new SandboxLaunchStages(new GithubProfile(GithubCredentials.ProfileToken), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock, secrets: new StubSecretPointers(new Dictionary<string, Result<string>>(StringComparer.Ordinal))));
        var missing = await missingStages.Request(PlannedStep(), chosenSession: null, CancellationToken.None);

        Expect.True(missing.IsError && string.Equals(missing.Error.Code, SindriErrors.LaunchGitHubTokenFailed.Code, StringComparison.Ordinal));
        Expect.Equal(SandboxReasons.NoKey, missing.Error.Extensions!.Single(e => e.Key == "reason").Value.GetString());

        var context = System.Text.Json.JsonDocument.Parse("""{"sources":{"github":{"token":"keychain:sindri-index/github"}}}""").RootElement.Clone();
        var failingSecrets = new StubSecretPointers(new Dictionary<string, Result<string>>(StringComparer.Ordinal) { ["keychain:sindri-index/github"] = SindriErrors.SecretUnresolved.With("keychain locked") });
        var unresolvedStages = new SandboxLaunchStages(new GithubProfile(GithubCredentials.ProfileToken, context), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock, secrets: failingSecrets));
        var unresolved = await unresolvedStages.Request(PlannedStep(), chosenSession: null, CancellationToken.None);

        Expect.True(unresolved.IsError && string.Equals(unresolved.Error.Code, SindriErrors.LaunchGitHubTokenFailed.Code, StringComparison.Ordinal));
        Expect.Equal(SandboxReasons.NoKey, unresolved.Error.Extensions!.Single(e => e.Key == "reason").Value.GetString());
        Expect.True(unresolved.Error.Message.Contains("context.sources.github.token", StringComparison.Ordinal));
    }

    private async Task<(SandboxLaunchStages Stages, SandboxPlan Plan)> WriteAgentAppToken(Action<string>? warn = null)
    {
        var stages = new SandboxLaunchStages(new GithubProfile(GithubCredentials.AgentApp), new EmptyLearn(), [_login], _inputs, Registry(), _clock, new AgentTokenRenewal(_tokens, _clock, warn));
        var asked = (await stages.Request(PlannedStep(), chosenSession: null, CancellationToken.None)).Value;
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked).Value;
        Expect.True((await stages.WritePolicy(asked, plan, Home, CancellationToken.None)).IsSuccess);
        return (stages, plan);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static UnixFileMode Mode(string path) => OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(path);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, Token);
        }

        Expect.True(condition());
    }

    [Fact]
    public async Task Request_leaves_a_Step_with_no_GitHub_credential_alone()
    {
        var built = await MakeWith(GithubCredentials.None).Request(Step(), chosenSession: null, CancellationToken.None);

        Expect.True(built.IsSuccess);
    }

    [Fact]
    public async Task Request_refuses_with_the_login_code_when_no_source_supports_the_agent()
    {
        var built = await Make(new FakeModelCredentialSource(ModelLoginSource.OwnerCopy)).Request(Step(), chosenSession: null, CancellationToken.None);

        Expect.True(built.IsError && string.Equals(built.Error.Code, SindriErrors.LaunchLoginUnavailable.Code, StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartEgress_without_socat_refuses_with_the_unavailable_code_and_Release_is_a_no_op()
    {
        var stages = Make();
        var (_, plan) = await PlanFor(new StepPolicy([], StepPermissionMode.Default, WritablePath: null));

        var started = await stages.StartEgress(plan, CancellationToken.None);
        await stages.Release(plan.Launch, CancellationToken.None);

        Expect.True(started.IsError && string.Equals(started.Error.Code, SindriErrors.LaunchSandboxUnavailable.Code, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_claude_Step_gets_its_policy_file_rewritten_with_the_plan_and_no_extra_arguments()
    {
        var policy = new StepPolicy([], StepPermissionMode.Default, WritablePath: null);
        var (asked, plan) = await PlanFor(policy);
        _inputs.Form = PolicyForm.ClaudeSettingsFile;

        var args = await Make().WritePolicy(asked, plan, Home, CancellationToken.None);

        Expect.True(args.IsSuccess && args.Value.Args.Count == 0);
        Expect.True(File.Exists(StepPolicyFile.PathFor(Home, plan.Launch)) && args.Value.To == StepPolicyFile.PathFor(Home, plan.Launch));
        Expect.True(!File.Exists(StepPolicyFile.PathFor(_inputs.PolicyDirectory(), plan.Launch)));
        Expect.True(args.Value.Apply(["claude", "--settings", args.Value.From!])[2] == args.Value.To);   // the argv points at the file in the session home
    }

    [Fact]
    public async Task A_codex_Step_gets_the_override_arguments_and_no_file()
    {
        var policy = new StepPolicy([], StepPermissionMode.Default, WritablePath: null);
        var (asked, plan) = await PlanFor(policy);
        _inputs.Form = PolicyForm.CodexOverrides;

        var args = await Make().WritePolicy(asked, plan, Home, CancellationToken.None);

        Expect.True(args.IsSuccess && args.Value.Args.Count > 0);
        Expect.True(!File.Exists(StepPolicyFile.PathFor(Home, plan.Launch)));
    }

    private void SeedAntigravityLogin(string ownerHome)
    {
        _ = Directory.CreateDirectory(Path.Combine(ownerHome, ".gemini", "antigravity-cli"));
        File.WriteAllText(Path.Combine(ownerHome, ".gemini", "antigravity-cli", "antigravity-oauth-token"),
            $$$"""{"token":{"access_token":"tok","expiry":"{{{_clock.GetUtcNow().AddHours(2):O}}}"}}""");
    }

    private string SeedAntigravitySkills(string ownerHome)
    {
        var toolkitSkills = Path.Combine(_temp.Path, "toolkit", "skills");
        _ = Directory.CreateDirectory(Path.Combine(toolkitSkills, "review"));
        _ = Directory.CreateDirectory(Path.Combine(toolkitSkills, "formal-verify"));
        _ = Directory.CreateDirectory(Path.Combine(toolkitSkills, "_shared"));
        File.WriteAllText(Path.Combine(toolkitSkills, "review", "SKILL.md"), "# review\n");
        File.WriteAllText(Path.Combine(toolkitSkills, "review", "block.yaml"), "schema: 1\n");
        File.WriteAllText(Path.Combine(toolkitSkills, "review", "requires.yaml"), "skills: [formal-verify]\n");
        File.WriteAllText(Path.Combine(toolkitSkills, "formal-verify", "SKILL.md"), "# formal\n");
        File.WriteAllText(Path.Combine(toolkitSkills, "_shared", "helper.sh"), "#!/bin/sh\n");
        _ = Directory.CreateDirectory(Path.Combine(ownerHome, ".gemini", "config", "skills"));
        _ = Directory.CreateSymbolicLink(Path.Combine(ownerHome, ".gemini", "config", "skills", "review"), Path.Combine(toolkitSkills, "review"));
        _ = Directory.CreateSymbolicLink(Path.Combine(ownerHome, ".gemini", "config", "skills", "formal-verify"), Path.Combine(toolkitSkills, "formal-verify"));
        return toolkitSkills;
    }

    [Fact]
    public async Task Antigravity_run_skill_stages_mcp_hooks_and_real_skill_files_into_the_login_dir()
    {
        var ownerHome = Path.Combine(_temp.Path, "owner");
        var sindriHome = Path.Combine(_temp.Path, "sindri");
        SeedAntigravityLogin(ownerHome);
        var toolkitSkills = SeedAntigravitySkills(ownerHome);
        _inputs.HostOverride = SandboxRequests.Host with { Home = ownerHome, SindriHome = sindriHome };
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(ownerHome, sindriHome), _clock);
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("# review\n")));
        var skill = new SkillLaunch("review", SkillTarget.Antigravity, SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "42" })
        {
            ManifestPath = Path.Combine(toolkitSkills, "review", "block.yaml"),
            SkillMdSha = sha,
        };
        var request = PlannedStep() with
        {
            Agent = AgentId.From("antigravity"),
            Step = PlannedStep().Step! with { Policy = new StepPolicy([], StepPermissionMode.Default, "/work/web", TurnMarkers: true) },
            Skill = skill,
        };

        var built = await Make(source).Request(request, chosenSession: null, CancellationToken.None);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        Assert.True(File.Exists(Path.Combine(loginDir, "config", "mcp_config.json")));
        Assert.Equal("{}\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "antigravity-cli", "settings.json"), Token));
        Assert.Contains("\"onboardingComplete\":true", await File.ReadAllTextAsync(Path.Combine(loginDir, "antigravity-cli", "cache", "onboarding.json"), Token), StringComparison.Ordinal);
        using var hooksDoc = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "hooks.json"), Token));
        var named = hooksDoc.RootElement.GetProperty("aw:sindri-turn-hooks");
        Assert.Contains(LaunchFiles.TurnEndedSuffix, named.GetProperty("Stop")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.Contains(LaunchFiles.PromptedSuffix, named.GetProperty("PreInvocation")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        var preToolCmd = named.GetProperty("PreToolUse")[0].GetProperty("hooks")[0].GetProperty("command").GetString();
        Assert.Contains(LaunchFiles.ToolRunningSuffix, preToolCmd, StringComparison.Ordinal);
        Assert.Contains("""{"decision":"allow"}""", preToolCmd, StringComparison.Ordinal);
        Assert.Contains(LaunchFiles.ToolRunningSuffix, named.GetProperty("PostToolUse")[0].GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.Equal("# review\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "skills", "review", "SKILL.md"), Token));
        Assert.Equal("# formal\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "skills", "formal-verify", "SKILL.md"), Token));
        Assert.Equal("#!/bin/sh\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "skills", "_shared", "helper.sh"), Token));
        Assert.Null(new FileInfo(Path.Combine(loginDir, "config", "skills", "review", "SKILL.md")).LinkTarget);
        Assert.Null(new DirectoryInfo(Path.Combine(loginDir, "config", "skills", "review")).LinkTarget);
    }

    [Fact]
    public async Task Antigravity_plain_step_without_turn_markers_stages_mcp_only_without_hooks_or_skills()
    {
        var ownerHome = Path.Combine(_temp.Path, "owner-plain");
        var sindriHome = Path.Combine(_temp.Path, "sindri-plain");
        SeedAntigravityLogin(ownerHome);
        _inputs.HostOverride = SandboxRequests.Host with { Home = ownerHome, SindriHome = sindriHome };
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(ownerHome, sindriHome), _clock);
        var request = PlannedStep() with
        {
            Agent = AgentId.From("antigravity"),
            Step = PlannedStep().Step! with { Policy = new StepPolicy([], StepPermissionMode.Default, "/work/web", TurnMarkers: false) },
        };

        var built = await Make(source).Request(request, chosenSession: null, CancellationToken.None);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        Assert.True(File.Exists(Path.Combine(loginDir, "config", "mcp_config.json")));
        Assert.Equal("{}\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "antigravity-cli", "settings.json"), Token));
        Assert.False(File.Exists(Path.Combine(loginDir, "config", "hooks.json")));
        Assert.False(Directory.Exists(Path.Combine(loginDir, "config", "skills")));
    }

    [Fact]
    public async Task Antigravity_staging_preserves_owner_mcp_servers_merges_sindri_and_allowlists_http_mcp_hosts()
    {
        var ownerHome = Path.Combine(_temp.Path, "owner-mcp");
        var sindriHome = Path.Combine(_temp.Path, "sindri-mcp");
        SeedAntigravityLogin(ownerHome);
        var configDir = Directory.CreateDirectory(Path.Combine(ownerHome, ".gemini", "config"));
        const string OwnerMcp = """{"mcpServers":{"vitalize":{"serverUrl":"https://skippy.vitalize-perview.com/mcp"},"linear":{"url":"https://mcp.linear.app/mcp"},"posthog":{"httpUrl":"https://mcp.posthog.com/mcp"},"serena":{"command":"uvx","args":["serena"]},"sindri":{"url":"http://127.0.0.1:9999/old"}}}""";
        await File.WriteAllTextAsync(Path.Combine(configDir.FullName, "mcp_config.json"), OwnerMcp, Token);
        _inputs.HostOverride = SandboxRequests.Host with { Home = ownerHome, SindriHome = sindriHome };
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(ownerHome, sindriHome), _clock);
        var request = PlannedStep() with
        {
            Agent = AgentId.From("antigravity"),
            Step = PlannedStep().Step! with { Policy = new StepPolicy([], StepPermissionMode.ReadOnly, WritablePath: null, TurnMarkers: false) },
        };

        var built = await Make(source).Request(request, chosenSession: null, CancellationToken.None);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        using var mcpDoc = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(built.Value.Login!.Handle.Value, "config", "mcp_config.json"), Token));
        var servers = mcpDoc.RootElement.GetProperty("mcpServers");
        Assert.Equal("https://skippy.vitalize-perview.com/mcp", servers.GetProperty("vitalize").GetProperty("serverUrl").GetString());
        Assert.Equal("https://mcp.linear.app/mcp", servers.GetProperty("linear").GetProperty("url").GetString());
        Assert.Equal("https://mcp.posthog.com/mcp", servers.GetProperty("posthog").GetProperty("httpUrl").GetString());
        Assert.Equal("uvx", servers.GetProperty("serena").GetProperty("command").GetString());
        Assert.Equal("http://127.0.0.1:7480/sindri/mcp", servers.GetProperty("sindri").GetProperty("url").GetString());

        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, built.Value).Value;
        var mcpGroup = Assert.Single(plan.Network.Groups, g => string.Equals(g.Name, "mcp", StringComparison.Ordinal));
        Assert.Equal(["mcp.linear.app", "mcp.posthog.com", "skippy.vitalize-perview.com"], mcpGroup.Hosts);
    }

    [Fact]
    public async Task Claude_and_codex_host_mcp_configs_populate_sandbox_mcp_host_group()
    {
        var ownerHome = Path.Combine(_temp.Path, "owner-cc-codex");
        var sindriHome = Path.Combine(_temp.Path, "sindri-cc-codex");
        _ = Directory.CreateDirectory(ownerHome);
        const string ClaudeJson = """{"mcpServers":{"linear":{"type":"http","url":"https://mcp.linear.app/mcp"}},"projects":{"/work/web":{"mcpServers":{"buildkite":{"type":"http","url":"https://api.buildkite.com/mcp"}}},"/work/other":{"mcpServers":{"other":{"type":"http","url":"https://ignored.other.example/mcp"}}}}}""";
        await File.WriteAllTextAsync(Path.Combine(ownerHome, ".claude.json"), ClaudeJson, Token);
        var codexDir = Directory.CreateDirectory(Path.Combine(ownerHome, ".codex"));
        var codexToml = string.Join('\n', "[mcp_servers.vitalize]", "url = \"https://skippy.vitalize-perview.com/mcp\"", "[mcp_servers.local]", "url = \"http://127.0.0.1:7410/sindri/mcp\"");
        await File.WriteAllTextAsync(Path.Combine(codexDir.FullName, "config.toml"), codexToml, Token);
        _inputs.HostOverride = SandboxRequests.Host with { Home = ownerHome, SindriHome = sindriHome };

        var claudeLogin = new FakeModelCredentialSource(ModelLoginSource.OwnerCopy).With(AgentId.From("claude-code"), LoginState.Ready);
        var claudeReq = (await Make(claudeLogin).Request(PlannedStep(), chosenSession: null, CancellationToken.None)).Value;
        var claudePlan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, claudeReq).Value;
        Assert.Equal(["api.buildkite.com", "mcp.linear.app"], Assert.Single(claudePlan.Network.Groups, g => g.Name == "mcp").Hosts);

        var codexLogin = new FakeModelCredentialSource(ModelLoginSource.OwnerCopy).With(AgentId.From("codex"), LoginState.Ready);
        var codexReq = (await Make(codexLogin).Request(PlannedStep() with { Agent = AgentId.From("codex") }, chosenSession: null, CancellationToken.None)).Value;
        var codexPlan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, codexReq).Value;
        Assert.Equal(["skippy.vitalize-perview.com"], Assert.Single(codexPlan.Network.Groups, g => g.Name == "mcp").Hosts);
    }

    [Fact]
    public void Extra_arguments_go_right_after_the_program_and_before_the_prompt()
    {
        var files = new PolicyFiles(["-c", "approval_policy=\"never\""]);

        var argv = files.Apply(["codex", "exec", "--", "do the thing"]);

        Expect.True(argv.SequenceEqual(["codex", "-c", "approval_policy=\"never\"", "exec", "--", "do the thing"], StringComparer.Ordinal));
    }

    private static LaunchRequest Asked(StepPolicy policy) =>
        A.LaunchRequest().InDirectory("/work/web").Unattended(new StepArgs(Model: null, Policy: policy, Ref: new StepRef("build", "agent"))).OnInstance(InstanceAddress.From("ITM-1/spec/1"), RunToken.For(1, 1)).Build();

    private async Task<(SandboxRequest Request, SandboxPlan Plan)> PlanFor(StepPolicy policy)
    {
        var asked = (await Make().Request(Asked(policy), chosenSession: null, CancellationToken.None)).Value;
        return (asked, SandboxPlanner.Build(SandboxMechanism.Bubblewrap, asked).Value);
    }

    internal sealed class NoProfile : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LoadedProfile?>(value: null));
    }

    private sealed class GithubProfile(GithubCredentials github, System.Text.Json.JsonElement? context = null) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<LoadedProfile?>(new LoadedProfile(
                new SindriProfile(1, "thor", Context: context, Sandbox: new SandboxSettings(Credentials: new SandboxCredentials(github))), ProfileHashing.Of("{}"u8), "/home/profile.yaml")));
    }

    private sealed class StubSecretPointers(IReadOnlyDictionary<string, Result<string>> values) : ISecretPointers
    {
        public Result<string> Resolve(SecretPointer secretPointer) =>
            values.TryGetValue(secretPointer.ToString(), out var value) ? value : SindriErrors.SecretUnresolved.With("not found");
    }

    internal sealed class EmptyLearn : ILearnHistory
    {
        public ValueTask<LearnHistory> Read(string repo, CancellationToken cancellationToken) => ValueTask.FromResult(new LearnHistory(FirstLearnRun: null, LearnRuns: 0, EndedAt: null));
    }

    internal sealed class StubInputs(string directory) : ISandboxLaunchInputs
    {
        public PolicyForm Form { get; set; }

        public SandboxHostFacts? HostOverride { get; set; }

        public string PolicyDirectory() => directory;

        public PolicyForm PolicyFormOf(AgentId agent) => Form;

        public DenialCounter? DenialCounterFor(LaunchId launch) => null;

        public SandboxHostFacts Host() => HostOverride ?? SandboxRequests.Host;

        public ValueTask<string> GitCommonDir(string repoPath, CancellationToken cancellationToken) => ValueTask.FromResult(repoPath + "/.git");

        public string RunAreaFor(LaunchId launch) => Host().SindriHome + "/launch/areas/" + launch.Value;

        public string? RunDirectoryFor(LaunchRequest request) => Host().SindriHome + "/workflow/runs/WFI-1/build/" + request.Launch.Value;

        public string NetDirFor(LaunchId launch) => "/net/" + launch.Value;

        public int SindriPort() => 7480;

        public int ProxyPort() => 3128;

        public int? RemotePort() => 7411;

        public string? TranscriptGlob(AgentId agent) => null;

        public string? ReportedSession(LaunchId launch) => null;
    }
}
