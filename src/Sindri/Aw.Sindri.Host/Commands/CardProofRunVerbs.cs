using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.GetJob;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri board card proof-run', 'proof-ingest' and 'merge': the owner's own way to prove a card with the board's command, to hand in a pack, and to merge the head that was proven. Exit 0 done, 1 refused or not proven, 2 an error, which a broken proof command is too.</summary>
/// <param name="client">The control plane.</param>
/// <param name="output">Where the answer goes.</param>
/// <param name="ensureRunning">Starts the control plane unless '--no-start' is set.</param>
/// <param name="clock">Times the wait for the proof.</param>
internal sealed class CardProofRunVerbs(
    ControlPlaneClient client, Output output,
    Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, TimeProvider? clock = null)
{
    internal const string Usage = "board card proof-run <card> --head <sha> [--json] [--no-start] | "
        + "board card proof-ingest <card> --pack <path> [--owner-attest] [--json] [--no-start] | "
        + "board card merge <card> --head <sha> [--json] [--no-start]";

    private const int Refused = 1;

    private const int Failed = 2;

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(1);

    private static readonly string[] _refusals = ["SND-PROOF-", "SND-MERGE-", "SND-AUTH-", "SND-CARD-"];

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var verb = args.Length > 0 ? args[0] : string.Empty;
        if (BoardCardArgs.Parse([.. args.Skip(1)]) is not { Words.Count: 1 } parsed || !Shaped(verb, parsed))
        {
            return await End(SindriErrors.InvalidInput.With("usage: sindri " + Usage), Failed).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        return down is not null ? await End(down, Failed).ConfigureAwait(false) : verb switch
        {
            "proof-run" => await Prove(parsed, ct).ConfigureAwait(false),
            "proof-ingest" => await Ingest(parsed, ct).ConfigureAwait(false),
            _ => await Merge(parsed, ct).ConfigureAwait(false),
        };
    }

    private static bool Shaped(string verb, BoardCardArgs parsed) => verb switch
    {
        "proof-run" or "merge" => parsed.Only("--head", "--json", "--no-start") && FixProof.IsCommit(parsed.Value("--head")),
        "proof-ingest" => parsed.Only("--pack", "--owner-attest", "--json", "--no-start") && parsed.Value("--pack") is not null,
        _ => false,
    };

    private async Task<int> Prove(BoardCardArgs parsed, CancellationToken ct)
    {
        var started = await client.Post<RunBoardProofRequest, JobStartedResponse>(
            "/sindri/board-cards/proof-run", new RunBoardProofRequest(parsed.Words[0], Head(parsed)), ct).ConfigureAwait(false);
        if (started.IsError)
        {
            return await Say(started.Error).ConfigureAwait(false);
        }

        var route = "/sindri/jobs/" + Uri.EscapeDataString(started.Value.Value.JobId.Value);
        while (true)
        {
            var read = await client.GetView<JobView>(route, ct).ConfigureAwait(false);
            if (read.IsError)
            {
                return await End(read.Error, Failed).ConfigureAwait(false);
            }

            var job = read.Value.Value;
            if (job.State is not (JobState.Running or JobState.Waiting))
            {
                return await Ended(job, parsed.Has("--json") ? read.Value.Body : default(ReadOnlyMemory<byte>?)).ConfigureAwait(false);
            }

            await Task.Delay(_poll, clock ?? TimeProvider.System, ct).ConfigureAwait(false);
        }
    }

    private async Task<int> Ended(JobView job, ReadOnlyMemory<byte>? body)
    {
        var code = job.State == JobState.Succeeded ? 0 : IsRefusal(job.Code) ? Refused : Failed;
        return body is { } json ? await output.Raw(json, code).ConfigureAwait(false)
            : await output.Text($"{(code == 0 ? "proven" : IsBroken(job.Code) ? "tool error" : "not proven")}: {job.Summary ?? job.Code}\n",
                code).ConfigureAwait(false);
    }

    private async Task<int> Ingest(BoardCardArgs parsed, CancellationToken ct)
    {
        string pack;
        try
        {
            var file = new FileInfo(parsed.Value("--pack")!);   // why: Shaped asks for it
            if (file.Length > PackOutcomeExtractor.MaxBytes)
            {
                return await End(SindriErrors.ProofHeadMismatch.With("the pack is larger than 512 KiB"), Refused).ConfigureAwait(false);
            }

            pack = await File.ReadAllTextAsync(file.FullName, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return await End(SindriErrors.InvalidInput.With("the pack can't be read: " + e.Message), Failed).ConfigureAwait(false);
        }

        var body = new IngestProofPackRequest(parsed.Words[0], pack, parsed.Has("--owner-attest"));
        var answer = await client.Post<IngestProofPackRequest, ProveFixResult>("/sindri/board-cards/proof-ingest", body, ct).ConfigureAwait(false);
        return answer.IsError ? await Say(answer.Error).ConfigureAwait(false)
            : parsed.Has("--json") ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"proven at {answer.Value.Value.Proof.NewCommit}\n", 0).ConfigureAwait(false);
    }

    // why two calls: the request names the pull request and base that were looked at, and the service refuses when either changed in between
    private async Task<int> Merge(BoardCardArgs parsed, CancellationToken ct)
    {
        var card = parsed.Words[0];
        var head = Head(parsed);
        var shown = await client.Get<GetCardMergeResponse>("/sindri/board-cards/" + Uri.EscapeDataString(card) + "/merge", ct).ConfigureAwait(false);
        if (shown.IsError)
        {
            return await Say(shown.Error).ConfigureAwait(false);
        }

        var pull = shown.Value.Value;
        if (!string.Equals(pull.Head, head, StringComparison.OrdinalIgnoreCase))
        {
            var moved = SindriErrors.MergeHeadMoved.With($"The head of {pull.Pull} is {pull.Head}, not {head}; nothing was merged");
            return await End(moved, Refused).ConfigureAwait(false);
        }

        var request = new MergeCardRequest(pull.Head, MergeRequestId.From(Guid.NewGuid().ToString("D")), card, pull.Pull) { Base = pull.Base };
        var merged = await client.Post<MergeCardRequest, MergeCardResponse>("/sindri/board-cards/merge", request, ct).ConfigureAwait(false);
        return merged.IsError ? await Say(merged.Error).ConfigureAwait(false)
            : parsed.Has("--json") ? await output.Raw(merged.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(
                $"{(merged.Value.Value.AlreadyMerged ? "already merged" : "merged")} {merged.Value.Value.Pull} at {merged.Value.Value.Head}\n", 0)
                .ConfigureAwait(false);
    }

    private static string Head(BoardCardArgs parsed) => (parsed.Value("--head") ?? string.Empty).ToLowerInvariant();

    // why: the change was not judged, so a script must not read it as a failed proof
    private static bool IsBroken(string? code) => code is not null && ProofFailures.Of(code) == ProofFailureKind.ToolError;

    // why: 'nobody knows whether it merged' is no refusal
    private static bool IsRefusal(string? code) =>
        code is not null && !IsBroken(code) && !string.Equals(code, SindriErrors.MergeUnknown.Code, StringComparison.Ordinal)
            && !string.Equals(code, SindriErrors.ProofStoreUnusable.Code, StringComparison.Ordinal)
        && _refusals.Any(p => code.StartsWith(p, StringComparison.Ordinal));

    private Task<int> Say(Error error) => End(error, IsRefusal(error.Code) ? Refused : Failed);

    private async Task<int> End(Error error, int code)
    {
        _ = await output.Error(error).ConfigureAwait(false);
        return code;
    }
}
