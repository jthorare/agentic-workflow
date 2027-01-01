using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Tests.Profile;

namespace Aw.Sindri.Tests.ApproveProfile;

/// <summary>
/// The bug check for issue 1147: 'profile approve' said "changed since the last approval: nothing" while the hash changed, because the diff lists a fixed set of keys and the hash covers
/// more (the index keys on a repo and at the top level, context, setup). Every change to a key the canonical JSON carries must show in the diff.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class DiffCoversHashedKeysCheckTests
{
    private static readonly SindriProfile _approved = new(1, "thor", Repos: [new RepoEntry("web", "/work/web")]);

    private static string Hash(SindriProfile profile) =>
        ProfileHashing.Of(ProfileReading.Canonical(profile, ProfileFiles.Options)).Value;

    private static SindriProfile WithRepoIndex(IndexSettings index) => _approved with { Repos = [new RepoEntry("web", "/work/web", index)] };

    [Fact]
    public void Adding_index_roles_and_demote_to_a_repo_shows_both_in_the_diff()
    {
        var live = WithRepoIndex(new IndexSettings(
            Roles: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["test"] = ["**/*.test.ts"] },
            Demote: ["test"]));

        var changes = ProfileDiff.Between(_approved, live);

        Assert.Contains(changes, static c => c.Contains("roles", StringComparison.Ordinal));
        Assert.Contains(changes, static c => c.Contains("demote", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_change_to_a_key_the_hash_covers_changes_the_diff()
    {
        using var context = JsonDocument.Parse("""{"repos":{"web":{"note":"x"}}}""");
        var changed = new (string Key, SindriProfile Live)[]
        {
            ("repo index.denyPaths", WithRepoIndex(new IndexSettings(DenyPaths: ["private/**"]))),
            ("repo index.ignore", WithRepoIndex(new IndexSettings(Ignore: ["demo"]))),
            ("repo index.maxFileKB", WithRepoIndex(new IndexSettings(MaxFileKB: 8))),
            ("repo index.embeddings", WithRepoIndex(new IndexSettings(Embeddings: new EmbeddingSettings(Model: "m")))),
            ("repo index.graph", WithRepoIndex(new IndexSettings(Graph: new GraphSettings(MaxMB: 2)))),
            ("index.denyPaths", _approved with { Index = new IndexSettings(DenyPaths: ["private/**"]) }),
            ("index.utilityGlobs", _approved with { Index = new IndexSettings(UtilityGlobs: ["**/util/**"]) }),
            ("index.maxTotalMB", _approved with { Index = new IndexSettings(MaxTotalMB: 9) }),
            ("index.concepts dependsOn", _approved with { Index = new IndexSettings(Concepts: [new ConceptSettings(Name: "Billing", DependsOn: ["orders"])]) }),
            ("index.concepts aliases", _approved with { Index = new IndexSettings(Concepts: [new ConceptSettings(Name: "Billing", Aliases: ["payments"])]) }),
            ("index.concepts owns", _approved with { Index = new IndexSettings(Concepts: [new ConceptSettings(Name: "Billing", Owns: ["invoices"])]) }),
            ("index.pages action concepts", _approved with { Index = new IndexSettings(Pages: [new PageSettings(Name: "Schedule week", Actions: [new PageActionSettings(Name: "Submit", Concepts: ["scheduling"])])]) }),
            ("setup.mcp", _approved with { Setup = new SetupSettings(SetupSettings.Off) }),
            ("setup.skipAccounts", _approved with { Setup = new SetupSettings { SkipAccounts = true } }),
            ("setup.skipFirstWorkflow", _approved with { Setup = new SetupSettings { SkipFirstWorkflow = true } }),
            ("setup.oauth.github", _approved with { Setup = new SetupSettings { Oauth = new SetupOauthSettings(Github: "Iv1.abc") } }),
            ("setup.oauth.linear", _approved with { Setup = new SetupSettings { Oauth = new SetupOauthSettings(Linear: "lin_abc") } }),
            ("review.login", _approved with { Review = new PrReviewSettings(Login: "octocat") }),
            ("review.settings checks need", _approved with { Review = new PrReviewSettings(Settings: new Dictionary<string, PrReviewSettingsEntry>(StringComparer.Ordinal) { ["api"] = new(Checks: [new PrReviewCheck("tests", "Tests", Need: new PrReviewNeed(Ci: "build"))]) }) }),
            ("review.projects", _approved with { Review = new PrReviewSettings(Projects: [new PrReviewProject("prj_1", Repos: ["acme/api"])]) }),
            ("todo.obsidian.vault", _approved with { Todo = new TodoSettings(new TodoObsidianSettings(Vault: "notes")) }),
            ("todo.obsidian.note", _approved with { Todo = new TodoSettings(new TodoObsidianSettings(Note: "Todo.md")) }),
            ("workflow.scoping.historyWindow", _approved with { Workflow = new WorkflowSettings(Scoping: new ScopingSettings(new HistoryWindowSettings(Since: "2026-01-01"))) }),
            ("workflow.poll.intervalSeconds", _approved with { Workflow = new WorkflowSettings(Poll: new PollSettings(IntervalSeconds: 60)) }),
            ("workflow.poll.catchUpPages", _approved with { Workflow = new WorkflowSettings(Poll: new PollSettings(CatchUpPages: 5)) }),
            ("workflow.poll.observeBoardPrs", _approved with { Workflow = new WorkflowSettings(Poll: new PollSettings(ObserveBoardPrs: true)) }),
            ("workflow.http.hosts", _approved with { Workflow = new WorkflowSettings { Http = new HttpSettings(["api.example.com"]) } }),
            ("workflow.callDepth", _approved with { Workflow = new WorkflowSettings { CallDepth = 2 } }),
            ("workflow.editor", _approved with { Workflow = new WorkflowSettings { Editor = "steps" } }),
            ("workflow.budget.tokens", _approved with { Workflow = new WorkflowSettings { Budget = new RunBudgetSettings(200000) } }),
            ("workflow.forEach.maxItems", _approved with { Workflow = new WorkflowSettings(ForEach: new ForEachSettings(MaxItems: 50)) }),
            ("workflow.forEach.batchSize", _approved with { Workflow = new WorkflowSettings(ForEach: new ForEachSettings(BatchSize: 5)) }),
            ("context", _approved with { Context = context.RootElement.Clone() }),
        };

        Array.ForEach(changed, c => AssertDiffSees(c.Key, c.Live));
    }

    [Fact]
    public void The_launch_keepOnStop_key_shows_in_the_diff() =>
        AssertDiffSees("launch.keepOnStop", _approved with { Launch = new LaunchSettings(KeepOnStop: false) });

    [Fact]
    public void The_waiting_notice_minutes_show_in_the_diff() =>
        AssertDiffSees("workflow.waitingNoticeMinutes", _approved with { Workflow = new WorkflowSettings { WaitingNoticeMinutes = 45 } });

    [Fact]
    public void Every_boards_prSync_key_shows_in_the_diff()
    {
        (string Key, SindriProfile Live)[] changed =
        [
            ("boards.prSync.filter", _approved with { Boards = new BoardSettings(new BoardPrSyncSettings(Filter: BoardPrFilter.All)) }),
            ("boards.prSync.authors", _approved with { Boards = new BoardSettings(new BoardPrSyncSettings(Authors: ["octocat"])) }),
            ("boards.prSync.staleHours", _approved with { Boards = new BoardSettings(new BoardPrSyncSettings(StaleHours: 48)) }),
            ("boards.triage.enabled", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(Enabled: true)) }),
            ("boards.triage.connection", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(Connection: "linear:work")) }),
            ("boards.triage.assigneeId", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(Assignee: "usr-joi")) }),
            ("boards.triage.bugLabelId", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(BugLabel: "lbl-bug")) }),
            ("boards.triage.allowedStateIds", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(AllowedStates: ["st-triage"])) }),
            ("boards.triage.allowedStateTypes", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(AllowedStateTypes: ["triage"])) }),
            ("boards.triage.workflowSlug", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(WorkflowSlug: "bug-to-pr")) }),
            ("boards.triage.defaultRepo", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(DefaultRepo: "acme/api")) }),
            ("boards.triage.teamRepos", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(TeamRepos: new Dictionary<string, string>(StringComparer.Ordinal) { ["team-eng"] = "acme/api" })) }),
            ("boards.triage.boardId", _approved with { Boards = new BoardSettings(Triage: new BoardTriageSettings(Board: "brd_oncall")) }),
            ("boards.babysitter.allowedReviewers", _approved with { Boards = new BoardSettings(Babysitter: new BoardBabysitterSettings(AllowedReviewers: ["jthorare"])) }),
            ("boards.maxConcurrentAgents", _approved with { Boards = new BoardSettings { MaxConcurrentAgents = 4 } }),
            ("boards.maxOpenAgents", _approved with { Boards = new BoardSettings { MaxOpenAgents = 40 } }),
            ("boards.hostPressure.maxSwapOutMiB", _approved with { Boards = new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxSwapOutMiB: 9) } }),
            ("boards.hostPressure.maxLoadPercent", _approved with { Boards = new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxLoadPercent: 9) } }),
            ("boards.hostPressure.maxHeavyWaiting", _approved with { Boards = new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxHeavyWaiting: 9) } }),
            ("boards.trustedIssueAuthors", _approved with { Boards = new BoardSettings { TrustedIssueAuthors = ["octocat"] } }),
        ];

        Array.ForEach(changed, c => AssertDiffSees(c.Key, c.Live));
    }

    [Fact]
    public void Every_change_to_the_code_index_switch_changes_the_diff() =>
        AssertDiffSees("index.code.enabled", _approved with { Index = new IndexSettings(Code: new CodeSettings(Enabled: false)) });

    [Fact]
    public void Every_change_to_a_worktrees_key_changes_the_diff()
    {
        AssertDiffSees("worktrees.strategy", _approved with { Worktrees = new WorktreeSettings(Strategy: WorktreeSettings.Clove) });
        AssertDiffSees("worktrees.root", _approved with { Worktrees = new WorktreeSettings(Root: "~/repos/aw-wt") });
        AssertDiffSees("worktrees.keep_after_run", _approved with { Worktrees = new WorktreeSettings { KeepAfterRun = "24h" } });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Setting_automatic_agent_switching_changes_the_diff(bool enabled) =>
        AssertDiffSees("quota.autoPivotEnabled", _approved with { Quota = new QuotaSettings(enabled) });

    [Fact]
    public void Every_change_to_a_digest_key_changes_the_diff()
    {
        AssertDiffSees("notifications.banners", _approved with { Notifications = new NotificationSettings(Banners: false) });
        AssertDiffSees("remote.stayAwake", _approved with { Remote = new RemoteSettings(StayAwake: false) });
        AssertDiffSees("digest.enabled", _approved with { Digest = new DigestSettings(Enabled: true) });
        AssertDiffSees("digest.timezone", _approved with { Digest = new DigestSettings(Timezone: "Europe/Oslo") });
        AssertDiffSees("digest.at", _approved with { Digest = new DigestSettings(At: "07:30") });
        AssertDiffSees("digest.quietHours", _approved with { Digest = new DigestSettings(QuietHours: "22:00-07:00") });
        AssertDiffSees("digest.quiet", _approved with { Digest = new DigestSettings(Quiet: ["nightly/notify"]) });
    }

    [Fact]
    public void Every_change_to_an_mcp_key_changes_the_diff() =>
        AssertDiffSees("mcp.surface", _approved with { Mcp = new McpProfileSettings(Surface: McpProfileSettings.Compact) });

    [Fact]
    public void Every_change_to_a_harness_key_changes_the_diff() =>
        AssertDiffSees("harness.gateway.enabled", _approved with { Harness = new HarnessProfileSettings(new GatewayProfileSettings(Enabled: true)) });

    [Fact]
    public void Every_change_to_a_repo_workflow_key_changes_the_diff() =>
        AssertDiffSees("repos.web.workflow.agentRules", _approved with { Repos = [new RepoEntry("web", "/work/web", Workflow: new RepoWorkflowSettings { AgentRules = "build with make" })] });

    private static void AssertDiffSees(string key, SindriProfile live)
    {
        Assert.True(Hash(live) != Hash(_approved), $"{key}: the premise is that the hash changes");
        Assert.True(ProfileDiff.Between(_approved, live).Count > 0, $"{key} changes the hash and the diff says nothing");
    }
}
