using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a Linear project's stored issues and the workspace's URL key from <see cref="IContextEngine"/>, scoped to the caller.</summary>
/// <param name="approvals">The live profile.</param>
/// <param name="engine">The stored issues.</param>
/// <param name="callers">Whose audience reads them.</param>
internal sealed class BoardLinearIssueSource(IApprovedProfile approvals, IContextEngine engine, ICallerContextAccessor callers)
{
    private const int MaxPages = 20;

    /// <summary>The project's issues, and the workspace's URL key when the engine knows it.</summary>
    internal async ValueTask<Result<(List<LinearIssueRow> Issues, string? Workspace)>> Read(ExternalId projectId, CancellationToken cancellationToken)
    {
        var scopes = await Scopes(cancellationToken).ConfigureAwait(false);
        if (scopes.IsError)
        {
            return scopes.Error;
        }

        var issues = await ReadIssues(projectId, scopes.Value.Caller, cancellationToken).ConfigureAwait(false);
        if (issues.IsError)
        {
            return issues.Error;
        }

        var workspace = await engine.WorkspaceUrlKey(scopes.Value.Owner, cancellationToken).ConfigureAwait(false);
        return (issues.Value, workspace.IsSuccess ? workspace.Value : null);
    }

    private async ValueTask<Result<List<LinearIssueRow>>> ReadIssues(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken)
    {
        var filter = new LinearIssueFilter(Project: projectId, Limit: LinearIssueFilter.MaxLimit);
        var issues = new List<LinearIssueRow>();
        LinearIssueCursor? cursor = null;
        for (var pageIndex = 0; pageIndex < MaxPages; pageIndex++)
        {
            var page = await engine.IssueList(filter, cursor, scope, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            issues.AddRange(page.Value.Issues);
            if (page.Value.Next is null)
            {
                break;
            }

            cursor = page.Value.Next;
        }

        return issues;
    }

    private async ValueTask<Result<(ContextScope Caller, ContextScope Owner)>> Scopes(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : SindriErrors.ProfileMissing.With("no profile yet (fix: sindri repo add <path>)");
        }

        ProfileRepoEntry[] repos = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var usable = ScopeRules.Usable(repos);
        return (new ContextScope(loaded.Profile.Context, usable, Caller()), new ContextScope(loaded.Profile.Context, usable, new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http)));
    }

    private ContextCaller Caller() =>
        callers.Current switch
        {
            { Class: CallerClass.Human } => new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http),
            { Class: CallerClass.Session, IsMate: true } => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Http),
            { Class: CallerClass.Session } s => new ContextCaller(ContextCallerKind.Session, s.Repo is { } r && ContextRepoName.TryFrom(r.Value, out var name) ? name : null, ContextClient.Http),
            _ => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service),
        };
}
