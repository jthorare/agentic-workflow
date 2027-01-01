using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Jobs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Starts the app of each commit and runs the check against it, three times each.</summary>
/// <param name="apps">Starts the app.</param>
/// <param name="checks">Runs the check.</param>
/// <param name="store">Reads the current check between runs.</param>
/// <param name="jobs">The running job: its progress takes a line per run.</param>
internal sealed class ProofRunner(IProofApps apps, IProofChecks checks, IProofStore store, IJobContextAccessor jobs)
{
    /// <summary>Makes the runs. It stops after the first run that says nothing: no later run can make a verdict of it.</summary>
    /// <param name="repoPath">The repo's main checkout.</param>
    /// <param name="check">The frozen script.</param>
    /// <param name="commits">The two commits.</param>
    /// <param name="cancellationToken">Cancels the runs; the app is stopped.</param>
    /// <returns>The runs with the last picture of each commit, or the error that means the app may not or can't be started.</returns>
    internal async ValueTask<Result<ProofRuns>> Run(string repoPath, FrozenProofCheck check, ProofCommitPair commits, CancellationToken cancellationToken)
    {
        var made = new ProofRuns();
        foreach (var at in new[] { (Side: ProofSide.Old, Commit: commits.Old), (Side: ProofSide.New, Commit: commits.New) })
        {
            var failed = await RunOn(at, repoPath, check, made, cancellationToken).ConfigureAwait(false);
            if (failed is not null)
            {
                return failed;
            }

            if (made.Runs is [.., { Answer: ProofAnswer.Unknown }])
            {
                break;
            }
        }

        return made;
    }

    private async ValueTask<Error?> RunOn((ProofSide Side, string Commit) at, string repoPath, FrozenProofCheck check, ProofRuns made, CancellationToken cancellationToken)
    {
        var (side, commit) = at;
        Say($"starting the app of the {Name(side)} commit");
        var started = await apps.Start(repoPath, commit, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            if (!string.Equals(started.Error.Code, SindriErrors.ProofAppFailed.Code, StringComparison.Ordinal))
            {
                return started.Error;
            }

            made.Add(new ProofRun(side, 1, ProofAnswer.Unknown, started.Error.Message), picture: null);
            return null;
        }

        var app = started.Value;
        await using (app.ConfigureAwait(false))
        {
            return await Repeat(app, at, check, made, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Error?> Repeat(IProofApp app, (ProofSide Side, string Commit) at, FrozenProofCheck check, ProofRuns made, CancellationToken cancellationToken)
    {
        var (side, commit) = at;
        for (var number = 1; number <= ProofRules.RunsPerSide; number++)
        {
            var current = await store.Check(check.Card, cancellationToken).ConfigureAwait(false);
            if (current.IsError)
            {
                return current.Error;
            }

            if (current.Value != check)
            {
                return SindriErrors.ProofCheckInvalid.With("The check changed during the proof. Start the proof again");
            }

            Say(string.Create(CultureInfo.InvariantCulture, $"run {number} of {ProofRules.RunsPerSide} on the {Name(side)} commit"));
            var run = await checks.Run(check.Script, app.Address, commit, cancellationToken).ConfigureAwait(false);
            if (!app.IsReady)
            {
                run = new ProofCheckRun(ProofAnswer.Unknown, "The app stopped answering during the check", Picture: null);
            }

            made.Add(new ProofRun(side, number, run.Answer, run.Reason), run.Picture);
            if (run.Answer == ProofAnswer.Unknown)
            {
                return null;
            }
        }

        return null;
    }

    private void Say(string line) => jobs.Current?.Progress.Report(line);

    private static string Name(ProofSide side) => side == ProofSide.Old ? "old" : "new";
}
