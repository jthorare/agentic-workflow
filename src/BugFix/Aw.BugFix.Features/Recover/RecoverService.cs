using System.Globalization;
using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Ports;
using Aw.BugFix.Core.Rules;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.BugFix.Features.Recover;

/// <summary>
/// Runs the frozen check twice in the caller's environment, on the old baseline commit and on the candidate's commit, and
/// writes a new bug fix whose baseline is that environment. The old state and its runs are only read. Nothing is carried
/// over as proof: the candidate gets the new run and no verdict, so judge still decides.
/// </summary>
internal sealed class RecoverService(IStateStore store, IRunLedger ledger, IFiles files, CheckExecution execution, CheckPin pin, WorkTree tree, TimeProvider clock)
    : IService<RecoverRequest, RecoverResponse>
{
    public ValueTask<Result<RecoverResponse>> Handle(RecoverRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(store.Load(request.From).Bind(old => Recover(request, old)));

    private Result<RecoverResponse> Recover(RecoverRequest request, BugFixState old)
    {
        var candidate = Eligible(request, old);
        var baseline = candidate.Bind(_ => Baseline(old));
        var red = baseline.Bind(_ => At(old, request.BaselineDirectory, old.Frozen.Baseline.Commit, "the baseline"));
        var green = red.Bind(_ => At(old, request.WorkingDirectory, candidate.Value.Commit, $"{request.Candidate.Value}'s commit"));
        var key = green.Bind(_ => ledger.CopyDigestKey(request.From, request.StateDirectory));
        if (key.IsError)
        {
            return key.Error;
        }

        var failing = Run(request, old, red.Value).Bind(run => Reproduces(old, baseline.Value.Record, baseline.Value.Log, run));
        if (failing.IsError)
        {
            return failing.Error;
        }

        var changed = Changed(old.Frozen.Check, failing.Value.Record);
        if (changed.IsError)
        {
            return changed.Error;
        }

        var check = old.Frozen.Check with { Environment = failing.Value.Record.Environment, ProgramSha256 = failing.Value.Record.ProgramSha256 };
        var moved = candidate.Value with { Worktree = request.WorkingDirectory };
        var passing = Run(request, old, green.Value).Bind(run => Proves(check, old.Frozen.Baseline.Commit, moved, run));
        var original = old.Frozen.Baseline.OriginalFailure ?? string.Join('\n', FailureLines.Of(baseline.Value.Log));
        return passing.Bind(pass => Save(request, old, new Proof(check, moved, failing.Value.Run, pass, changed.Value, original)));
    }

    private Result<Candidate> Eligible(RecoverRequest request, BugFixState old)
    {
        if (ledger.RecoveredTo(request.From) is { } moved)
        {
            return BugFixErrors.RecoveryRefused.With($"{request.From} was already recovered into {moved}; continue there (or recover from it)");
        }

        // Before any run: the new directory is written to, so it can't be the old one or another bug fix's.
        var target = store.Load(request.StateDirectory);
        if (target.IsSuccess || target.Error.Code != BugFixErrors.StateMissing.Code)
        {
            return BugFixErrors.RecoveryRefused.With($"{request.StateDirectory} already holds a bug fix; name a new directory");
        }

        return old.Require(Phase.Fix, Phase.Evaluate).Bind(_ => old.Find(request.Candidate)).Bind<Candidate>(candidate =>
        {
            if (old.Frozen.Check.Kind != CheckKind.Test)
            {
                return BugFixErrors.RecoveryRefused.With("only a test check freezes an environment; rebuild the app and run-ui again");
            }

            if (candidate.Attempt != old.Attempt)
            {
                return BugFixErrors.RecoveryRefused.With(string.Create(CultureInfo.InvariantCulture, $"{candidate.Id.Value} belongs to attempt {candidate.Attempt}, not the current one"));
            }

            return candidate.Run is null
                ? candidate
                : BugFixErrors.RecoveryRefused.With($"a run is already recorded for {candidate.Id.Value}; recovery never replaces a result (judge a passing one, start a new attempt after a failing one)");
        });
    }

    // The old red, as it was registered, and what it printed: the new one must repeat its exit code and failure.
    private Result<(RunRecord Record, string Log)> Baseline(BugFixState old) =>
        ledger.Read(old.Frozen.Baseline.Evidence).Bind(stored => EvidenceRule.Accept(old, stored)).Bind(record =>
        {
            var log = files.ReadText(record.Output);
            return log.IsSuccess
                ? Results.Success((Record: record, Log: log.Value))
                : BugFixErrors.RecoveryRefused.With($"the baseline run's log {record.Output} can't be read, so a new failure can't be compared with the one that reproduced the bug");
        });

    // A clean checkout at exactly that commit, holding the frozen check (or, for a candidate, what CheckPin accepts later).
    private Result<string> At(BugFixState old, string directory, string commit, string what) =>
        tree.Clean(old, directory, $"recover needs a clean checkout of {what}").Bind<string>(checkout => checkout.Head == commit
            ? checkout.Root
            : BugFixErrors.RecoveryRefused.With($"{directory} is at {checkout.Head}, not {what} {commit}"));

    private Result<(RegisteredRun Run, RunRecord Record)> Run(RecoverRequest request, BugFixState old, string root)
    {
        var check = old.Frozen.Check;
        var directory = files.FullPath(root, check.Directory);
        return execution.Execute(old, request.StateDirectory, directory, files.FullPath(root, check.Path), check.Command ?? []);
    }

    private Result<(RegisteredRun Run, RunRecord Record)> Reproduces(BugFixState old, RunRecord before, string beforeLog, (RegisteredRun Run, RunRecord Record) red)
    {
        if (red.Record.CheckSha256 != old.Frozen.Check.Sha256)
        {
            return BugFixErrors.CheckNotFrozen.With($"the check file {old.Frozen.Check.Path} is not the one frozen at the baseline");
        }

        return red.Record.AsBaseline().Bind<(RegisteredRun, RunRecord)>(record =>
        {
            if (record.ExitCode != before.ExitCode)
            {
                return BugFixErrors.RecoveryRefused.With(string.Create(CultureInfo.InvariantCulture, $"the baseline now exits {record.ExitCode}, it exited {before.ExitCode} when the bug was reproduced; that is another failure (see {record.Output})"));
            }

            var log = files.ReadText(record.Output);
            return log.IsSuccess && FailureLines.Same(beforeLog, before.Checkout, log.Value, record.Checkout)
                ? red
                : BugFixErrors.RecoveryRefused.With($"the baseline now fails with other output than when the bug was reproduced, e.g. a missing dependency; that is another failure (compare {before.Output} and {record.Output})");
        });
    }

    // Names only: the digests are comparable because the new directory has the old key.
    private static Result<IReadOnlyList<string>> Changed(FrozenCheck old, RunRecord record)
    {
        var missing = old.Environment.Keys.Where(name => !record.Environment.ContainsKey(name)).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            return BugFixErrors.RecoveryRefused.With($"{string.Join(", ", missing)} was frozen at the baseline and this run has none; set it (and name it in AW_BUGFIX_CHECK_ENV) so it stays checked");
        }

        List<string> changed = [.. record.Environment.Keys.Where(name => record.Environment[name] != old.Environment.GetValueOrDefault(name)).Order(StringComparer.Ordinal)];
        if (record.ProgramSha256 != old.ProgramSha256)
        {
            changed.Add("program");
        }

        return changed.Count > 0
            ? Results.Success<IReadOnlyList<string>>(changed)
            : BugFixErrors.RecoveryRefused.With("nothing differs from the frozen environment or program; use run-test and record-run");
    }

    // record-run's own checks against the new frozen check, then the pass.
    private Result<RegisteredRun> Proves(FrozenCheck check, string baseline, Candidate candidate, (RegisteredRun Run, RunRecord Record) green) =>
        pin.Verify(check, baseline, candidate, green.Record)
            .Bind(_ => check.Accepts(green.Record))
            .Bind<RegisteredRun>(record => record.Outcome == RunOutcome.Passed
                ? green.Run
                : BugFixErrors.RecoveryRefused.With($"{candidate.Id.Value} fails the check in the new environment (see {record.Output})"));

    private Result<RecoverResponse> Save(RecoverRequest request, BugFixState old, Proof proof) =>
        store.Locked(request.From, () => store.Locked(
            request.StateDirectory,
            () => Eligible(request, old).Bind<RecoverResponse>(_ =>
            {
                var now = clock.GetUtcNow();
                var (check, candidate, red, green, changed, original) = proof;
                var proven = candidate with { Run = new CandidateRun(green.Evidence, Passed: true, now) };
                var state = (old with { Check = check, Baseline = old.Frozen.Baseline with { Evidence = red.Evidence, OriginalFailure = original }, Runs = [red, green] })
                    .With(proven)
                    .Step(Phase.Evaluate, $"recover {proven.Id.Value} from {request.From}; changed: {string.Join(", ", changed)}", now, green.Evidence);
                store.Save(request.StateDirectory, state);
                ledger.MarkRecovered(request.From, request.StateDirectory);
                return new RecoverResponse(request.StateDirectory, proven.Id, changed, red.Evidence, green.Evidence, NextStep.For(state));
            }),
            create: true));

    // What the two runs showed: the check as now frozen, the candidate in its new checkout, and what differs.
    private sealed record Proof(FrozenCheck Check, Candidate Candidate, RegisteredRun Red, RegisteredRun Green, IReadOnlyList<string> Changed, string OriginalFailure);
}
