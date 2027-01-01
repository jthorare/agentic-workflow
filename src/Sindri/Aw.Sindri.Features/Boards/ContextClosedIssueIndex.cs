using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// <see cref="IClosedIssueIndex"/> combining GitHub REST checks (via <see cref="IGitHubIssueStateReader"/> for <c lang="text">GH-&lt;num&gt;</c> cards)
/// and Context's stored Linear issues (for Linear keys like <c lang="text">FRN-8949</c> whose <c lang="text">state_type</c> is completed, canceled, or duplicate).
/// </summary>
[AwService(AwServiceLifetime.Scoped, typeof(IClosedIssueIndex))]
internal sealed class ContextClosedIssueIndex(IApprovedProfile approvals, IContextEngine engine, IGitHubIssueStateReader? github = null) : IClosedIssueIndex
{
    public async ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issues);
        if (issues.Count == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var githubIssues = issues.Where(static i => i.TryGitHub(out _, out _)).ToList();
        var linearIssues = issues.Where(static i => !i.TryGitHub(out _, out _)).ToList();
        var closed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (github is not null && githubIssues.Count > 0)
        {
            var ghClosed = await github.Closed(githubIssues, cancellationToken).ConfigureAwait(false);
            if (!ghClosed.IsError)
            {
                closed.UnionWith(ghClosed.Value);
            }
        }

        if (linearIssues.Count > 0)
        {
            await CollectClosedLinear(linearIssues, closed, cancellationToken).ConfigureAwait(false);
        }

        return closed;
    }

    private async ValueTask CollectClosedLinear(List<BoardIssueRef> linearIssues, HashSet<string> closed, CancellationToken cancellationToken)
    {
        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return;
        }

        ProfileRepoEntry[] entries = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var scope = new ContextScope(loaded.Profile.Context, ScopeRules.Usable(entries), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));

        foreach (var issue in linearIssues)
        {
            if (LinearIssueKey.Parse(issue.Key.Trim()) is { IsError: false, Value: var parsed }
                && await engine.IssueGet(parsed, scope, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { Removed: false } detail }
                && IsLinearClosed(detail.Issue.Fields.StateType))
            {
                _ = closed.Add(issue.Key);
            }
        }
    }

    internal static bool IsLinearClosed(string? stateType) =>
        string.Equals(stateType, "completed", StringComparison.OrdinalIgnoreCase)
        || string.Equals(stateType, "canceled", StringComparison.OrdinalIgnoreCase)
        || string.Equals(stateType, "duplicate", StringComparison.OrdinalIgnoreCase);
}
