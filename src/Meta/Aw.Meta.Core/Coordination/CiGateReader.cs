using Aw.Kernel;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Gate;
using Aw.Meta.Core.Github;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Coordination;

/// <summary>Reads what GitHub says about a pull request's head and records it as a CI gate: gate-run does this, and so does merge-run when it has no current record.</summary>
public sealed class CiGateReader(IMetaConfig config, RepoCommands repo, IGateStore gates, TimeProvider clock)
{
    private const string Fields = "headRefOid,isDraft,title,state";

    /// <summary>Reads once and saves the record, whose Main is empty: GitHub judged the checks, not a merge onto main.</summary>
    /// <param name="team">The team, in ci mode.</param>
    /// <param name="pr">The pull request number.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The saved record, or an error (nothing is recorded then).</returns>
    public async ValueTask<Result<GateRecord>> Read(TeamConfig team, int pr, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        var github = repo.Cancelling(cancellationToken);
        var read = team.Gate.UsesAllChecks ? await ReadEveryCheck(github, team, pr).ConfigureAwait(false) : await ReadRequiredChecks(github, team, pr).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var (head, steps) = read.Value;
        var record = new GateRecord(pr, head, string.Empty, [GateConfig.CiScope], steps, CiGate.Overall(steps), clock.GetUtcNow()) { Stack = [] };
        var saved = await gates.Save(record, cancellationToken).ConfigureAwait(false);
        return saved.IsError ? saved.Error : saved.Value;
    }

    /// <summary>In ci mode, reads again when an open pull request has no passing CI record at its current head. Does nothing in local mode.</summary>
    /// <param name="pr">The pull request number.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Success, or why the read failed.</returns>
    public async ValueTask<Result<Unit>> ReadIfStale(int pr, CancellationToken cancellationToken)
    {
        var team = await config.Load(cancellationToken).ConfigureAwait(false);
        if (team.IsError || !team.Value.Gate.IsCi)
        {
            return team.IsError ? team.Error : Results.Ok();
        }

        var view = await repo.Cancelling(cancellationToken).View(team.Value.Repo, pr, Fields).ConfigureAwait(false);
        var latest = await gates.Latest(pr, cancellationToken).ConfigureAwait(false);
        if (view.IsError || latest.IsError)
        {
            return view.IsError ? view.Error : latest.Error;
        }

        if (view.Value.State != PrState.Open || PassesAt(latest.Value, view.Value.Head))
        {
            return Results.Ok();
        }

        var read = await Read(team.Value, pr, cancellationToken).ConfigureAwait(false);
        return Refreshed(team.Value, read);
    }

    // With a local stand-in a failed read is no reason to stop: the assessment says what CI lacks.
    private static Result<Unit> Refreshed(TeamConfig team, Result<GateRecord> read) => read.IsError && !team.Gate.LocalFallback ? read.Error : Results.Ok();

    private static bool PassesAt(GateRecord? latest, string head) =>
        latest is { Verdict: GateVerdict.Pass } gate && CiGate.IsCiRecord(gate) && string.Equals(gate.Head, head, StringComparison.Ordinal);

    private static async ValueTask<Result<(string Head, IReadOnlyList<GateStep> Steps)>> ReadRequiredChecks(RepoCommands github, TeamConfig team, int pr)
    {
        var view = await github.CiView(team.Repo, pr, reviews: !team.Gate.RequireApproval).ConfigureAwait(false);
        var required = view.IsError ? Results.Failure<IReadOnlyList<RequiredCheck>>(view.Error) : await github.RequiredChecks(team.Repo, pr).ConfigureAwait(false);
        if (required.IsError)
        {
            return required.Error;
        }

        if (required.Value.Count == 0)
        {
            return MetaErrors.NoRequiredChecks.With($"no required checks on {(view.Value.Base.Length == 0 ? "the base branch" : view.Value.Base)}; a repo with no branch protection must not merge on a CI gate, so nothing was recorded");
        }

        return (view.Value.Head, CiGate.Steps(view.Value, required.Value, team.Gate));
    }

    // The head is read before and after the checks: gh reads the checks of whatever head there is then, so a push in between fails the record.
    private static async ValueTask<Result<(string Head, IReadOnlyList<GateStep> Steps)>> ReadEveryCheck(RepoCommands github, TeamConfig team, int pr)
    {
        var before = await github.CiView(team.Repo, pr, reviews: !team.Gate.RequireApproval).ConfigureAwait(false);
        if (before.IsError)
        {
            return before.Error;
        }

        var checks = await github.AllChecks(team.Repo, pr, before.Value.Head).ConfigureAwait(false);
        var after = checks.IsError ? Results.Failure<PrCiState>(checks.Error) : await github.CiView(team.Repo, pr, reviews: !team.Gate.RequireApproval).ConfigureAwait(false);
        if (after.IsError)
        {
            return after.Error;
        }

        var head = before.Value.Head;
        var steps = CiGate.Steps(after.Value, checks.Value, team.Gate);
        if (!string.Equals(after.Value.Head, head, StringComparison.Ordinal))
        {
            steps = [.. steps, new GateStep("head", GateVerdict.Fail, $"the head moved from {head} to {after.Value.Head} while the checks were read; run gate-run again")];
        }

        return (head, steps);
    }
}
