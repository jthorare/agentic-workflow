using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.ReadPullRequests;

/// <summary>
/// Adds one repo to 'context.sources.github.repos' the way 'sindri profile set' writes a key: comments and order stay, and the edited text is read and checked before the atomic write. The next tick of index-sync reads the repo.
/// </summary>
/// <param name="live">The live profile.</param>
/// <param name="lists">Plans the edit.</param>
/// <param name="writer">Writes the plan.</param>
/// <param name="parser">Reads the edited text.</param>
/// <param name="context">Checks the context section.</param>
internal sealed class ReadPullRequestsService(IProfileSource live, IProfileListWriter lists, IProfileKeyWriter writer, IProfileTextParser parser, IContextEngine context) : IService<ReadPullRequestsRequest, ReadPullRequestsResponse>
{
    private const string Key = "context.sources.github.repos";

    public async ValueTask<Result<ReadPullRequestsResponse>> Handle(ReadPullRequestsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        var read = loaded.Bind(l => Repos(l.Profile));
        if (read.IsError)
        {
            return read.Error;
        }

        if (string.IsNullOrEmpty(request.Repo) || !UnreadPullRepos.InProfile(request.Repo, [.. (loaded.Value.Profile.Repos ?? []).Select(static r => r.Name)]))
        {
            return SindriErrors.InvalidInput.With("repo must be owner/name, and the profile must have a repo of that name (fix: sindri repo add <path>)");
        }

        return read.Value.Contains(request.Repo, StringComparer.OrdinalIgnoreCase) ? new ReadPullRequestsResponse(request.Repo, Changed: false) : Add(request.Repo, read.Value);
    }

    // Nothing is written unless the edited text reads back as the old list with the repo at its end.
    private Result<ReadPullRequestsResponse> Add(string repo, IReadOnlyList<string> before)
    {
        var plan = lists.PlanAdd(Key, repo);
        if (plan.IsError)
        {
            return plan.Error;
        }

        var after = parser.Parse(plan.Value.Text, plan.Value.Path).Bind(l => Repos(l.Profile));
        if (after.IsError)
        {
            return after.Error;
        }

        if (!after.Value.SequenceEqual(before.Append(repo), StringComparer.Ordinal))
        {
            return SindriErrors.ProfileInvalid.With($"{plan.Value.Path} has a layout Sindri won't edit (fix: add {repo} to {Key} by hand)");
        }

        var saved = writer.Save(plan.Value);
        return saved.IsError ? saved.Error : new ReadPullRequestsResponse(repo, Changed: true);
    }

    private Result<IReadOnlyList<string>> Repos(SindriProfile profile)
    {
        var settings = context.CheckSettings(profile.Context, [.. (profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))]);
        return settings.IsError ? settings.Error : Results.Success(settings.Value.GitHub?.Repos ?? []);
    }
}
