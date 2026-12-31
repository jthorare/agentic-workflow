using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Features;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Workshop.Core;

namespace Aw.Sindri.Host.Workshop;

/// <summary>Starts the approved workshop steps in a private checkout at the requested commit. The card's files stay untouched.</summary>
internal sealed class WorkshopProofApps(
    WorkshopWorktrees trees,
    IWorkshopStarts starts,
    IWorkshopRunner runner,
    ISindriHome home,
    TimeProvider clock) : IProofApps
{
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan _checkoutTimeout = TimeSpan.FromMinutes(2);

    public async ValueTask<Result<IProofApp>> Start(string repoPath, string commit, CancellationToken cancellationToken)
    {
        var repo = await trees.Find(repo: null, repoPath, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var folder = Path.Combine(home.Path, "proofs", "apps", Guid.NewGuid().ToString("N"));
        OwnerOnly.EnsureDirectory(folder);
        WorkshopRun? run = null;
        var opened = false;
        try
        {
            if (!await Task.Run(() => Checkout(repoPath, commit, folder, cancellationToken), cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return SindriErrors.ProofAppsMissing.With("Git could not check out the commit for the proof");
            }

            var started = await starts.Start(repo.Value with { Worktree = folder }, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }

            run = started.Value;
            var ready = await Ready(run, cancellationToken).ConfigureAwait(false);
            opened = ready.IsSuccess;
            return ready;
        }
        finally
        {
            if (!opened)
            {
                await Clean(runner, run, folder).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<Result<IProofApp>> Ready(WorkshopRun run, CancellationToken cancellationToken)
    {
        var began = clock.GetTimestamp();
        while (run.State == WorkshopRunState.Starting && clock.GetElapsedTime(began) < TimeSpan.FromHours(1))
        {
            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(false);
            var next = runner.List().FirstOrDefault(r => r.Id == run.Id);
            if (next is null)
            {
                return SindriErrors.ProofAppFailed.With("The app ended before it was ready");
            }

            run = next;
        }

        return run is { State: WorkshopRunState.Ready, Url: { } url } && Uri.TryCreate(url, UriKind.Absolute, out var address) && address.IsLoopback
            ? new App(runner, run, address)
            : SindriErrors.ProofAppFailed.With(run.Detail ?? "The app did not become ready on loopback");
    }

    // A local clone borrows objects without creating branches or taking the card's working files.
    private static bool Checkout(string repo, string commit, string folder, CancellationToken cancellationToken)
    {
        var git = new ProcessToolRunner();
        bool Run(params string[] args) =>
            git.Run("git", ["--no-replace-objects", "-c", "core.hooksPath=/dev/null", .. args], _checkoutTimeout, options: null, cancellationToken) is { Outcome: ToolOutcome.Exited, ExitCode: 0 };

        return commit.Length is 40 or 64 && commit.All(char.IsAsciiHexDigit)
            && Run("clone", "--local", "--shared", "--no-checkout", "--", repo, folder)
            && Run("-C", folder, "checkout", "--detach", commit, "--");
    }

    private static async ValueTask Clean(IWorkshopRunner runner, WorkshopRun? run, string folder)
    {
        if (run is not null)
        {
            var ended = await runner.Stop(run.Id, CancellationToken.None).ConfigureAwait(false);
            if (ended.IsError || ended.Value.State == WorkshopRunState.StillRunning)
            {
                return;
            }
        }

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class App(IWorkshopRunner runner, WorkshopRun run, Uri address) : IProofApp
    {
        public Uri Address { get; } = address;

        public bool IsReady => runner.List().Any(r => r.Id == run.Id && r.State == WorkshopRunState.Ready && string.Equals(r.Url, run.Url, StringComparison.Ordinal));

        public ValueTask DisposeAsync() => Clean(runner, run, run.Worktree);
    }
}
