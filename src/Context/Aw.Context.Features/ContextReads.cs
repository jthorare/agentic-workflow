using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Projects;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Features.GetProjects;
using Aw.Context.Features.MapHeads;
using Aw.Context.Features.ReadIssues;
using Aw.Context.Features.RelinkPinAliases;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features;

/// <summary>The small calls behind the facade that watchers and pages make: where the mapped repos stand, the stored projects, the pin-alias relink, the stored Linear issues and the open pull requests.</summary>
internal sealed class ContextReads(
    IService<MapHeadsRequest, IReadOnlyList<RepoHead>> heads,
    IService<GetProjectFactsRequest, ProjectFactsAnswer> projects,
    IService<RelinkPinAliasesRequest, RelinkPinAliasesResult> relink,
    IContextLibrary library,
    IssueReads issues,
    PullRecords pulls,
    LibraryHost? libraryHost = null)
{
    /// <summary>The design-doc library's reads.</summary>
    public IContextLibrary Library { get; } = library;

    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken)
    {
        var open = await pulls.Open(cancellationToken).ConfigureAwait(false);
        return open.IsError ? open.Error : Results.Success<IReadOnlyList<StoredRecord>>([.. open.Value.Where(r => audience.Allows(r.Audience, r.Key))]);
    }

    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken)
    {
        var read = await pulls.GetMany(keys, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var found = read.Value.ToDictionary(static r => r.Key);
        return keys.Distinct().Select(key => found.GetValueOrDefault(key)).OfType<StoredRecord>()
            .Where(pull => pull is { Kind: RecordKind.Pr, RemovedAt: null } && pull.Source.Value == "github" && audience.Allows(pull.Audience, pull.Key))
            .ToList();
    }

    public ValueTask<Result<IReadOnlyList<RepoHead>>> Heads(ContextScope scope, CancellationToken cancellationToken) => heads.Handle(new MapHeadsRequest(scope), cancellationToken);

    public ValueTask<Result<RelinkPinAliasesResult>> RelinkPinAliases(ContextScope scope, CancellationToken cancellationToken) => relink.Handle(new RelinkPinAliasesRequest(scope), cancellationToken);

    public ValueTask<Result<ProjectFactsAnswer>> Projects(ProjectFactsRequest request, ContextScope scope, CancellationToken cancellationToken) =>
        projects.Handle(new GetProjectFactsRequest(request, scope), cancellationToken);

    public ValueTask<Result<LinearIssuePage>> IssueList(LinearIssueFilter filter, LinearIssueCursor? after, ContextScope scope, CancellationToken cancellationToken) =>
        issues.List(filter, after, scope, cancellationToken);

    public ValueTask<Result<LinearIssueRow?>> IssueGet(RecordKey key, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Get(key, scope, cancellationToken);

    public ValueTask<Result<LinearIssueDetail?>> IssueGet(LinearIssueKey key, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Get(key, scope, cancellationToken);

    public ValueTask<Result<LinearIssueCounts>> IssueCounts(LinearIssueFilter filter, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Counts(filter, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearIssueTitle>>> IssueTitles(int limit, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Titles(limit, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearSubtask>>> IssueSubtasks(IReadOnlyList<string> identifiers, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Subtasks(identifiers, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearCommentRow>>> IssueComments(RecordKey key, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Comments(key, scope, cancellationToken);

    public ValueTask<Result<LinearTeamLookups?>> IssueLookups(string team, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Lookups(team, scope, cancellationToken);

    public ValueTask<Result<UserRef?>> LinearViewer(CancellationToken cancellationToken) => issues.Viewer(cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<ExternalId, string>>> ProjectTitles(IReadOnlyList<ExternalId> projects, ContextScope scope, CancellationToken cancellationToken) =>
        issues.ProjectTitles(projects, scope, cancellationToken);

    public ValueTask<Result<string?>> WorkspaceUrlKey(ContextScope scope, CancellationToken cancellationToken) =>
        issues.WorkspaceUrlKey(scope, cancellationToken);

    public ValueTask<Result<LinearSince>> IssueSince(DateTimeOffset marker, ExternalId viewer, ContextScope scope, CancellationToken cancellationToken) =>
        issues.Since(marker, viewer, scope, cancellationToken);

    // why: the library's path rules need the machine's home folders, which the host passes in (Core reads no environment); a host that gave none checks the shape only
    public Result<ContextSettings> CheckLibrary(ContextSettings settings) =>
        settings.Library is null || libraryHost is null ? settings : LibraryPaths.Resolve(settings.Library, libraryHost).Map(_ => settings);
}
