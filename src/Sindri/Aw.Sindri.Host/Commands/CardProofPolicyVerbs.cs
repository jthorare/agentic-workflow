using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri board card proof-policy' and 'proof-accept-baseline': what a card's proof has to show, and which new pictures are the ones to compare with. Exit 0 done, 1 refused, 2 an error.</summary>
/// <param name="client">The control plane.</param>
/// <param name="output">Where the answer goes.</param>
/// <param name="ensureRunning">Starts the control plane unless '--no-start' is set.</param>
internal sealed class CardProofPolicyVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board card proof-policy <card> --mode metric-delta|invariant-only|exempt "
        + "[--head <sha>] [--reason <text>] [--json] [--no-start] | "
        + "board card proof-accept-baseline <card> --head <sha> (--baseline-key <key> | --accept-all) [--json] [--no-start]";

    private const int Failed = 2;

    private static readonly string[] _refusals = ["SND-PROOF-", "SND-AUTH-", "SND-CARD-", "SND-BOARD-003"];

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var sets = args is ["proof-policy", ..];
        if (BoardCardArgs.Parse([.. args.Skip(1)]) is not { Words.Count: 1 } parsed || !(sets ? SetsPolicy(parsed) : Accepts(parsed)))
        {
            return await End(SindriErrors.InvalidInput.With("usage: sindri " + Usage), Failed).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        return down is not null ? await End(down, Failed).ConfigureAwait(false)
            : sets ? await Set(parsed, ct).ConfigureAwait(false)
            : await Accept(parsed, ct).ConfigureAwait(false);
    }

    /// <summary>A policy by its word.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The policy, or null.</returns>
    internal static ProofPolicyMode? ModeOf(string? word) => word switch
    {
        "metric-delta" => ProofPolicyMode.MetricDelta,
        "invariant-only" => ProofPolicyMode.InvariantOnly,
        "exempt" => ProofPolicyMode.Exempt,
        _ => null,
    };

    private static bool SetsPolicy(BoardCardArgs parsed) => parsed.Only("--mode", "--head", "--reason", "--json", "--no-start")
        && ModeOf(parsed.Value("--mode")) is not null && (parsed.Value("--head") is not { } head || FixProof.IsCommit(head));

    private static bool Accepts(BoardCardArgs parsed) => parsed.Only("--head", "--baseline-key", "--accept-all", "--json", "--no-start")
        && FixProof.IsCommit(parsed.Value("--head")) && parsed.Has("--accept-all") == (parsed.Value("--baseline-key") is null);

    private async Task<int> Set(BoardCardArgs parsed, CancellationToken ct)
    {
        var request = new SetCardProofPolicyRequest(
            parsed.Words[0], ModeOf(parsed.Value("--mode")) ?? default, parsed.Value("--head")?.ToLowerInvariant(), parsed.Value("--reason"));
        var answer = await client.Post<SetCardProofPolicyRequest, SetCardProofPolicyResponse>(
            "/sindri/board-cards/proof-policy", request, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Say(answer.Error).ConfigureAwait(false);
        }

        var at = answer.Value.Value.Policy.ExemptHead is { } head ? " at " + head : string.Empty;
        return parsed.Has("--json") ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{answer.Value.Value.Card.Value} {parsed.Value("--mode")}{at}\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Accept(BoardCardArgs parsed, CancellationToken ct)
    {
        var body = new FixProofEndpoints.AcceptProofBaselineBody((parsed.Value("--head") ?? string.Empty).ToLowerInvariant(), parsed.Value("--baseline-key"),
            parsed.Has("--accept-all"));
        var route = "/sindri/board-cards/" + Uri.EscapeDataString(parsed.Words[0]) + "/proof/accept-baseline";
        var answer = await client.Post<FixProofEndpoints.AcceptProofBaselineBody, AcceptProofBaselineResponse>(route, body, ct).ConfigureAwait(false);
        return answer.IsError ? await Say(answer.Error).ConfigureAwait(false)
            : parsed.Has("--json") ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"accepted {string.Join(", ", answer.Value.Value.Accepted)}\n", 0).ConfigureAwait(false);
    }

    // what the card's history says about a policy or an accepted picture
    internal static string Words(BoardCardHistoryRow line) => line.Change == BoardCardChange.ProofPolicySet ? "proof policy" : "new picture accepted";

    private Task<int> Say(Error error) => End(
        error, Array.Exists(_refusals, p => error.Code.StartsWith(p, StringComparison.Ordinal)) && error.Code != SindriErrors.ProofStoreUnusable.Code
            ? 1
            : Failed);

    private async Task<int> End(Error error, int code)
    {
        _ = await output.Error(error).ConfigureAwait(false);
        return code;
    }
}
