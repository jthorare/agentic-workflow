using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.SetupSources;

/// <summary>
/// What the setup list reads of the profile: the repos the live file names, and whether it is there (a missing file is "no profile", a file with a mistake
/// is an error the list shows as that step's failure).
/// </summary>
/// <param name="live">The live profile file.</param>
/// <param name="git">The repos' git facts, kept 30 seconds, so reading the list runs no git per request.</param>
/// <param name="profileFile">Says whether the profile file is on disk, to tell a new home from a file it can't read</param>
/// <param name="workflows">The workflows, to find hello-sindri.</param>
/// <param name="picker">Which agent a workflow step takes.</param>
/// <param name="runs">The workflow runs, to find hello-sindri's succeeded one.</param>
internal sealed class ProfileSetupReader(IProfileSource live, RepoGitCache git, IProfileFile profileFile, IWorkflowStore workflows, IWorkflowRunStore runs, AgentPicker picker)
{
    private const int RunsLooked = 50;
    private static readonly WorkflowSlug _hello = WorkflowSlug.From("hello-sindri");

    internal async ValueTask<Result<RepoFact>> Repos(CancellationToken cancellationToken)
    {
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return IsAbsent(loaded.Error) ? new RepoFact(0) : Unreadable(loaded.Error);
        }

        var repos = loaded.Value.Profile.Repos ?? [];
        List<SetupItem> items = [];
        foreach (var repo in repos)
        {
            items.Add(new SetupItem(repo.Name, SetupState.Done, GitLine(await git.Of(repo.Path, cancellationToken).ConfigureAwait(false))));
        }

        return new RepoFact(repos.Count) { Items = new SetupItems(items) };
    }

    // The source answers SND-PROFILE-004 for a file it can't read (#3345); a SND-PROFILE-001 with the file on disk is read the same way, so the probe still guards a race (#3341).
    private bool IsAbsent(Error error) => error.Code == SindriErrors.ProfileMissing.Code && !profileFile.Exists();

    private static Error Unreadable(Error error) =>
        error.Code == SindriErrors.ProfileMissing.Code || error.Code == SindriErrors.ProfileUnreadable.Code ? SindriErrors.ProfileInvalid.With(SindriErrors.ProfileUnreadableFix) : error;

    // "On main at 1a2b3c4": what git said when it was last asked (at most 30 seconds ago); null when git can't read the folder.
    private static string? GitLine(RepoGit? facts) => facts switch
    {
        null => null,
        { DefaultBranch: { } branch, Head: { } head } => $"On {branch} at {head}",
        { DefaultBranch: { } branch } => $"On {branch}, no commit yet",
        { Head: { } head } => $"At {head}",
        _ => null,
    };

    internal async ValueTask<Result<ProfileFact>> Presence(CancellationToken cancellationToken)
    {
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            // a missing file is "no profile"; a file with a mistake, or one that is there and can't be read, is the step's failure
            return IsAbsent(loaded.Error) ? new ProfileFact(ProfilePresence.Missing) : Unreadable(loaded.Error);
        }

        return new ProfileFact(ProfilePresence.Present) { Preview = ProfilePreview.Lines(loaded.Value.Profile) };
    }

    // The agent a workflow step takes when it names none (L21): the first of the agreed order that can start here, or none.
    internal async ValueTask<Result<AgentFact>> Agent(CancellationToken cancellationToken)
    {
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError && loaded.Error.Code != SindriErrors.ProfileMissing.Code)
        {
            return loaded.Error;
        }

        var first = await picker.First(cancellationToken).ConfigureAwait(false);
        return new AgentFact(first.IsSuccess ? AgentOrder.Name(first.Value.Agent) : null);
    }

    // The hello-sindri step (step 8): the dismissal is in the profile ('setup.skipFirstWorkflow'); a succeeded run of hello-sindri comes from the workflow runs.
    internal async ValueTask<Result<FirstWorkflowFact>> FirstWorkflow(CancellationToken cancellationToken)
    {
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error.Code != SindriErrors.ProfileMissing.Code ? loaded.Error : new FirstWorkflowFact(Succeeded: false, Dismissed: false);
        }

        return new FirstWorkflowFact(await HelloSucceeded(cancellationToken).ConfigureAwait(false), Dismissed: loaded.Value.Profile.Setup?.SkipFirstWorkflow == true);
    }

    // Derived, nothing stored: hello-sindri has a succeeded run. A read that fails counts as "not yet", so the step shows todo and the next read tries again.
    private async ValueTask<bool> HelloSucceeded(CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || listed.Value.FirstOrDefault(static w => w.Slug == _hello) is not { } hello)
        {
            return false;
        }

        var recent = await runs.Recent(hello.Id, offset: 0, limit: RunsLooked, cancellationToken).ConfigureAwait(false);
        return recent.IsSuccess && recent.Value.Any(static r => r.Status == WorkflowRunStatus.Succeeded);
    }
}
