using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Jobs;
using ProofAge = Aw.Sindri.Contracts.Home.Http.ProofAge;
using ProofAnswer = Aw.Sindri.Contracts.Home.Http.ProofAnswer;
using ProofSide = Aw.Sindri.Contracts.Home.Http.ProofSide;
using ProofTally = Aw.Sindri.Contracts.Home.Http.ProofTally;
using ProofVerdict = Aw.Sindri.Contracts.Home.Http.ProofVerdict;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board card proof-check|prove|proof' (issue 7049): hand in a card's check, run it on the old and the new commit as a job, and read the newest proof. 'proof' exits 0 only for a
/// proof that says "fixed" and still belongs to the card's commit and check, and 1 for every other state.
/// </summary>
/// <param name="client">Calls the control plane.</param>
/// <param name="output">Prints the answer.</param>
/// <param name="ensureRunning">Starts the control plane when it isn't running.</param>
internal sealed class CardProofVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board card proof-check <card> --file <path> [--json] [--no-start] | board card prove <card> [--old <commit>] [--json] [--no-start] | board card proof <card> [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var verb = args.Length > 0 ? args[0] : string.Empty;
        if (BoardCardArgs.Parse([.. args.Skip(1)]) is not { Words.Count: 1 } parsed || !Shaped(verb, parsed))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        return down is not null ? await output.Error(down).ConfigureAwait(false) : verb switch
        {
            "proof-check" => await HandIn(parsed, ct).ConfigureAwait(false),
            "prove" => await Prove(parsed, ct).ConfigureAwait(false),
            _ => await Show(parsed, ct).ConfigureAwait(false),
        };
    }

    private static bool Shaped(string verb, BoardCardArgs parsed) => verb switch
    {
        "proof-check" => parsed.Only("--file", "--json", "--no-start") && parsed.Value("--file") is not null,
        "prove" => parsed.Only("--old", "--json", "--no-start"),
        "proof" => parsed.Only("--json", "--no-start"),
        _ => false,
    };

    private async Task<int> HandIn(BoardCardArgs parsed, CancellationToken ct)
    {
        string script;
        try
        {
            script = await File.ReadAllTextAsync(parsed.Value("--file")!, ct).ConfigureAwait(false);   // why: Shaped asks for it
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return await output.Error(SindriErrors.InvalidInput.With("the check file can't be read: " + e.Message)).ConfigureAwait(false);
        }

        var answer = await client.Post<FreezeProofCheckRequest, FreezeProofCheckResponse>("/sindri/board-cards/proof-check", new FreezeProofCheckRequest(parsed.Words[0], script), ct).ConfigureAwait(false);
        return answer.IsError ? await output.Error(answer.Error).ConfigureAwait(false)
            : parsed.Has("--json") ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{(answer.Value.Value.Changed ? "kept" : "unchanged")} check {answer.Value.Value.Hash[..12]}\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Prove(BoardCardArgs parsed, CancellationToken ct)
    {
        var started = await client.Post<ProveFixRequest, JobStartedResponse>("/sindri/board-cards/prove", new ProveFixRequest(parsed.Words[0], parsed.Value("--old")), ct).ConfigureAwait(false);
        return started.IsError ? await output.Error(started.Error).ConfigureAwait(false)
            : parsed.Has("--json") ? await output.Raw(started.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"job {started.Value.Value.JobId.Value} started (sindri jobs show {started.Value.Value.JobId.Value}, then sindri board card proof {parsed.Words[0]})\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Show(BoardCardArgs parsed, CancellationToken ct)
    {
        var answer = await client.Get<GetFixProofResponse>("/sindri/board-cards/" + Uri.EscapeDataString(parsed.Words[0]) + "/proof", ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var read = answer.Value.Value;
        var code = read.Status == ProofStatus.Proven ? 0 : 1;
        return parsed.Has("--json") ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false) : await output.Text(Text(read), code).ConfigureAwait(false);
    }

    private static string Text(GetFixProofResponse read)
    {
        if (read.Proof is not { } proof)
        {
            return read.CheckHash is null ? "no check\n" : $"check {read.CheckHash[..12]}, no verdict yet\n{Lines(read.Check)}{Tally(read.Tally)}";
        }

        var text = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"{Word(proof.Verdict)}{Age(read.Age)}  {proof.Reason}");
        if (proof.Kind == ProofKind.VerificationPack)
        {
            return Pack(text, proof);
        }

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"old {proof.OldCommit[..12]}  new {proof.NewCommit[..12]}  check {proof.CheckHash[..12]}  {proof.At:u}");
        if (proof.OldNamedBy is { } by)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"old commit named by hand by {by}");
        }

        _ = text.Append(Lines(proof.Steps)).Append(Tally(read.Tally));
        foreach (var run in proof.Runs)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {(run.Side == ProofSide.Old ? "old" : "new")} {run.Number}  {Word(run.Answer)}{(run.Reason is { } reason ? "  " + reason : string.Empty)}");
        }

        return text.ToString();
    }

    // why Sindri's own rule: the words must name the command only when Sindri would take it
    private static bool Waits(ProofVisualBaselineSummary v) =>
        new Core.FixProofs.ProofVisualBaselineSummary(v.BaselineKey, v.DiffScore, v.PageLintCount, v.JudgeVerdict, v.AfterSha256, v.AcceptedAt).CanAccept();

    private static string Seen(ProofVisualBaselineSummary visual) =>
        (visual.DiffScore is { } score ? string.Create(CultureInfo.InvariantCulture, $"{score * 100:0.0}% changed") : "no accepted picture yet")
        + ", " + visual.JudgeVerdict + (visual.AcceptedBy is { } by ? ", accepted by " + by : string.Empty);

    private static string Pack(StringBuilder text, FixProof proof)
    {
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"commit {proof.NewCommit[..12]}  by {proof.Provenance}  {proof.At:u}");
        foreach (var outcome in proof.Outcomes)
        {
            _ = text.Append("  ").AppendLine(Line(outcome));
        }

        foreach (var visual in proof.VisualBaselines ?? [])
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  screen {visual.BaselineKey}: {Seen(visual)}");
        }

        if (proof.VisualBaselines?.Any(Waits) == true)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture,
                $"look at the new pictures, then: sindri board card proof-accept-baseline {proof.Card.Value} --head {proof.NewCommit} --accept-all");
        }

        return text.Append(proof.PendingSubjectiveKind is null ? string.Empty : "a person must still look at it\n").ToString();
    }

    internal static string Line(ProofOutcome outcome) =>
        $"{outcome.Headline}: {outcome.Before} -> {outcome.After}{(outcome.Unit is null ? string.Empty : " " + outcome.Unit)}";

    private static string Lines(IReadOnlyList<string> steps) => string.Concat(steps.Select(static s => "  " + s + "\n"));

    private static string Tally(ProofTally? tally) =>
        tally is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"checked {tally.Times} times, {tally.Others} with another verdict ({tally.OthersHere} on these two commits), {tally.WithoutVerdict} without a verdict\n");

    private static string Word(ProofVerdict verdict) => verdict switch
    {
        ProofVerdict.Fixed => "fixed",
        ProofVerdict.StillThere => "still there",
        ProofVerdict.NeverFailed => "the check doesn't show the fault",
        ProofVerdict.ComesAndGoes => "comes and goes",
        ProofVerdict.CantTell => "can't tell",
        _ => "can't tell",
    };

    private static string Word(ProofAnswer answer) => answer switch
    {
        ProofAnswer.Passed => "passes",
        ProofAnswer.Failed => "fails",
        ProofAnswer.Unknown => "says nothing",
        _ => "says nothing",
    };

    private static string Age(ProofAge? age) => age switch
    {
        ProofAge.CommitChanged => " (out of date: the card has a newer commit)",
        ProofAge.CheckChanged => " (out of date: the check was changed)",
        ProofAge.CommitUnknown => " (the card's commit can't be read)",
        ProofAge.Current or null => string.Empty,
        _ => string.Empty,
    };
}
