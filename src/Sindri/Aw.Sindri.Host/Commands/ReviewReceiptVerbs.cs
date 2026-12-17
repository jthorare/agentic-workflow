using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.RecordReviewReceipt;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri review receipt write &lt;link&gt; [--json]' (issue 5222, position 03): a Sindri-launched reviewer records that it reviewed the pull
/// request's current diff. It posts the link only (POST /sindri/reviews/receipts); serve builds the receipt from the forge and the caller's
/// launch, and refuses anyone else (SND-READY-006). It never starts serve: a launched reviewer runs under one. Exit 0 recorded or already
/// recorded, 1 serve not running, 2 refused or bad arguments.
/// </summary>
/// <param name="client">The API client; it sends X-Sindri-Launch from AW_SINDRI_LAUNCH.</param>
/// <param name="output">Where answers go.</param>
/// <param name="ensureRunning">Checks serve is up (never launches it here).</param>
/// <param name="environment">Reads AW_SINDRI_LAUNCH_SECRET, sent as X-Sindri-Launch-Secret (never in the body).</param>
internal sealed class ReviewReceiptVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning, Func<string, string?> environment)
{
    internal const string Usage = "review receipt write <link> [--json]";

    private const string Route = "/sindri/reviews/receipts";
    private const string SecretVariable = "AW_SINDRI_LAUNCH_SECRET";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        var (link, json) = args switch
        {
            ["write", var l] when !l.StartsWith('-') => (l, false),
            ["write", var l, "--json"] when !l.StartsWith('-') => (l, true),
            ["write", "--json", var l] when !l.StartsWith('-') => (l, true),
            _ => (null, false),
        };
        if (link is null)
        {
            return await output.Error(SindriErrors.InvalidInput.With($"'review receipt {string.Join(' ', args)}' isn't a receipt command: {Usage}")).ConfigureAwait(false);
        }

        if (await ensureRunning(false, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var request = new RecordReviewReceiptRequest(link);
        var sent = environment(SecretVariable) is { Length: > 0 } secret
            ? await client.PostProven<RecordReviewReceiptRequest, RecordReviewReceiptResponse>(Route, request, secret, ct).ConfigureAwait(false)
            : await client.Post<RecordReviewReceiptRequest, RecordReviewReceiptResponse>(Route, request, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text(Line(link, sent.Value.Value), 0).ConfigureAwait(false);
    }

    private static string Line(string link, RecordReviewReceiptResponse answer)
    {
        var r = answer.Receipt;
        var verified = r.AuthorsVerified ? "authors verified" : "authors unverified";
        return $"receipt {(answer.Recorded ? "recorded" : "already recorded")}: {link} at {r.Head[..Math.Min(12, r.Head.Length)]}, diff {r.DiffDigest[..Math.Min(12, r.DiffDigest.Length)]}, reviewer {r.ReviewerSession} ({verified})\n";
    }
}
