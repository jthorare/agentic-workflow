using System.Reflection;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.ApproveProfile;

/// <summary>
/// The drift guard for issue 1147: the profile diff is a hand-written list of paths (ProfileDiff.Flatten), and the hash covers every property of these records. A property added to one of
/// them fails here until it is pinned below, and pinning it means giving it a path in <see cref="ProfileDiff"/> (and a case in <see cref="DiffCoversHashedKeysCheckTests"/>).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ProfileDiffDriftGuardTests
{
    private static readonly (Type Type, string[] Properties)[] _pinned =
    [
        (typeof(SindriProfile), ["SchemaVersion", "User", "Tenant", "Repos", "Services", "Api", "Workflow", "Context", "Index", "Launch", "Agents", "Setup", "Sandbox", "Review", "Todo", "Worktrees", "Boards", "Digest", "Mcp", "Harness", "Remote", "Notifications", "Quota"]),
        (typeof(QuotaSettings), ["AutoPivotEnabled"]),
        (typeof(RepoEntry), ["Name", "Path", "Index", "Workflow"]),
        (typeof(RepoWorkflowSettings), ["Judge", "AgentRules"]),
        (typeof(IndexSettings), ["DenyPaths", "UtilityGlobs", "MaxFileKB", "MaxTotalMB", "Embeddings", "Graph", "Roles", "Concepts", "Ignore", "Demote", "Pages", "Code"]),
        (typeof(CodeSettings), ["Enabled"]),
        (typeof(EmbeddingSettings), ["Enabled", "Url", "Model"]),
        (typeof(GraphSettings), ["Enabled", "MaxMB"]),
        (typeof(ConceptSettings), ["Id", "Name", "Summary", "Aliases", "Features", "Paths", "DependsOn", "Owns"]),
        (typeof(PageSettings), ["Id", "Name", "Repo", "Surface", "Actions"]),
        (typeof(PageActionSettings), ["Id", "Name", "Action", "Concepts"]),
        (typeof(SetupSettings), ["Mcp", "SkipAccounts", "SkipFirstWorkflow", "Oauth"]),
        (typeof(SetupOauthSettings), ["Github", "Linear"]),
        (typeof(ApiSettings), ["Port"]),
        (typeof(ServiceSettings), ["Every"]),
        (typeof(LaunchSettings), ["Default", "Repos", "ConfirmWindow", "KeepOnStop"]),
        (typeof(LaunchRepoSettings), ["Default"]),
        (typeof(AgentSettings), ["SoftLimit", "Targets"]),
        (typeof(AgentLimits), ["DailyBudget", "StepArgvHash"]),
        (typeof(WorkflowSettings), ["DeskTimeout", "EventHold", "Effects", "DispatchDelay", "Judge", "Agent", "Forge", "Route", "Packs", "Line", "Plan", "Prove", "Build", "Ship", "Design", "Review", "Steps", "Docs", "Pr", "Scoping", "Poll", "Http", "CallDepth", "Editor", "ForEach", "Budget", "WaitingNoticeMinutes"]),
        (typeof(PollSettings), ["IntervalSeconds", "CatchUpPages", "ObserveBoardPrs"]),
        (typeof(HttpSettings), ["Hosts"]),
        (typeof(RunBudgetSettings), ["Tokens"]),
        (typeof(ScopingSettings), ["HistoryWindow"]),
        (typeof(ForEachSettings), ["MaxItems", "BatchSize"]),
        (typeof(HistoryWindowSettings), ["Since", "Before"]),
        (typeof(PrReviewSettings), ["Login", "Credential", "Settings", "Projects"]),
        (typeof(PrReviewSettingsEntry), ["Extends", "Panels", "Groups", "Collapse", "Risky", "Checks"]),
        (typeof(TodoSettings), ["Obsidian"]),
        (typeof(TodoObsidianSettings), ["Vault", "Note"]),
        (typeof(WorktreeSettings), ["Strategy", "Root", "KeepAfterRun"]),
        (typeof(BoardSettings), ["Babysitter", "HostPressure", "MaxConcurrentAgents", "MaxOpenAgents", "PrSync", "Triage", "TrustedIssueAuthors"]),
        (typeof(BoardBabysitterSettings), ["AllowedReviewers"]),
        (typeof(BoardHostPressureSettings), ["MaxSwapOutMiB", "MaxLoadPercent", "MaxHeavyWaiting"]),
        (typeof(BoardPrSyncSettings), ["Filter", "Authors", "StaleHours", "Stale"]),
        (typeof(BoardTriageSettings), ["Enabled", "Connection", "Assignee", "BugLabel", "AllowedStates", "AllowedStateTypes", "WorkflowSlug", "DefaultRepo", "TeamRepos", "Board", "IsEnabled", "EffectiveWorkflowSlug"]),
        (typeof(HarnessProfileSettings), ["Gateway"]),
        (typeof(GatewayProfileSettings), ["Enabled"]),
        (typeof(RemoteSettings), ["StayAwake"]),
        (typeof(NotificationSettings), ["Banners"]),
        (typeof(DigestSettings), ["Enabled", "Timezone", "At", "QuietHours", "Quiet"]),
        (typeof(McpProfileSettings), ["Surface"]),
        (typeof(PrReviewProject), ["Project", "Repos", "Settings"]),
        (typeof(PrReviewGroup), ["Name", "Globs"]),
        (typeof(PrReviewRisky), ["Globs", "Why"]),
        (typeof(PrReviewCheck), ["Key", "Title", "When", "Need"]),
        (typeof(PrReviewNeed), ["Ci", "App", "ChangedWith", "Covers", "Body", "Manual", "Command"]),
    ];

    [Fact]
    public void Every_property_of_the_hashed_records_is_one_the_diff_was_written_for()
    {
        foreach (var (type, pinned) in _pinned)
        {
            var actual = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(static p => p.Name).Order(StringComparer.Ordinal).ToList();
            var expected = pinned.Order(StringComparer.Ordinal).ToList();

            Assert.True(
                actual.SequenceEqual(expected, StringComparer.Ordinal),
                $"{type.Name} now has [{string.Join(", ", actual)}] but the diff was written for [{string.Join(", ", expected)}]: give the new property a path in ProfileDiff.Flatten, add it to DiffCoversHashedKeysCheckTests, then pin it here");
        }
    }
}
