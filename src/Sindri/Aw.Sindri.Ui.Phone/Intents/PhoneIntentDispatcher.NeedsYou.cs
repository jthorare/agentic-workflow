using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Needs You read and live server-verified HighRisk == false answer handlers.</summary>
public sealed partial class PhoneIntentDispatcher
{
    private async Task<IntentResponse> HandleCheckNeedsYouAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var run = await _runner.ExecuteAsync(
            "CheckNeedsYou",
            request.ComputerId,
            isIdempotentRead: true,
            async (ctx, ct) =>
            {
                var list = await ctx.Api.NeedsYou(ctx.Address, ct).ConfigureAwait(false);
                return list.IsError
                    ? (Result<IntentResponse>)list.Error
                    : _formatter.FormatNeedsYou(list.Value.Rows, ctx.Saved.Computer.Id.Value, ctx.Saved.Computer.Name, ctx.MultipleComputers);
            },
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error);
    }

    private async Task<IntentResponse> HandleAnswerNeedsYouAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RowId)
            || (string.IsNullOrWhiteSpace(request.Choice) && string.IsNullOrWhiteSpace(request.Text)))
        {
            return IntentResponse.Failure("INTENT-INVALID-REQUEST", "Specify which item to answer and what to reply.");
        }

        var run = await _runner.ExecuteAsync(
            "AnswerNeedsYou",
            request.ComputerId,
            isIdempotentRead: false,
            (ctx, ct) => AnswerLiveNeedsYouAsync(ctx, request, ct),
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error);
    }

    private async Task<Result<IntentResponse>> AnswerLiveNeedsYouAsync(IntentRunContext ctx, IntentRequest request, CancellationToken ct)
    {
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var live = await ctx.Api.NeedsYou(ctx.Address, ct).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var row = FindNeedsYouRow(live.Value.Rows, request.RowId!); // why: validated non-whitespace in HandleAnswerNeedsYouAsync
        if (row is null)
        {
            return IntentResponse.Failure("INTENT-ITEM-GONE", IntentSpokenFormatter.TruncateText($"That item is no longer waiting{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.")) with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        // Security invariant (D3): always verify live SSH row.HighRisk == false; null or true must open the foreground app behind IAppLock.
        if (row.HighRisk != false)
        {
            var title = _formatter.Scrub(row.Title);
            var prompt = IntentSpokenFormatter.TruncateText($"Open Sindri to confirm {title}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
            return IntentResponse.Foreground("high_risk", prompt, "needs_you", row.Id) with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        return await SubmitLowRiskAnswerAsync(ctx, row, request, mac, ct).ConfigureAwait(false);
    }

    private async Task<Result<IntentResponse>> SubmitLowRiskAnswerAsync(
        IntentRunContext ctx,
        NeedsYouRowView row,
        IntentRequest request,
        string mac,
        CancellationToken ct)
    {
        if (row.Id.StartsWith("question:", StringComparison.Ordinal))
        {
            return await SubmitWorkflowQuestionAsync(ctx, row, request, mac, ct).ConfigureAwait(false);
        }

        var decision = await ResolveDecisionAsync(ctx, row, ct).ConfigureAwait(false);
        if (decision.IsError)
        {
            return decision.Error;
        }

        var optionId = ResolveDecisionOption(decision.Value, request.Choice ?? request.Text ?? string.Empty);
        if (optionId is null)
        {
            return IntentResponse.Failure("INTENT-INVALID-CHOICE", "That choice isn't available for this item.") with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        var decided = await ctx.Api.Decide(ctx.Address, decision.Value.Id, new DecideRequest(optionId, request.Text), ct).ConfigureAwait(false);
        if (decided.IsError)
        {
            return decided.Error;
        }

        var spoken = IntentSpokenFormatter.TruncateText($"Answered {_formatter.Scrub(row.Title)}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = ctx.Saved.Computer.Id.Value, ComputerName = mac };
    }

    private async Task<Result<IntentResponse>> SubmitWorkflowQuestionAsync(
        IntentRunContext ctx,
        NeedsYouRowView row,
        IntentRequest request,
        string mac,
        CancellationToken ct)
    {
        if (row.Id.Split(':') is not ["question", var at, var occurrence, var node, .. var rest])
        {
            return IntentResponse.Failure("INTENT-INVALID-REQUEST", "That question can't be answered headlessly.");
        }

        int? item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var body = new AnswerQuestionBodyView(request.Text, item, request.Choice, request.Ask ?? row.Ask);
        var answered = await ctx.Api.AnswerQuestion(ctx.Address, $"{at}:{occurrence}", node, body, ct).ConfigureAwait(false);
        if (answered.IsError)
        {
            return answered.Error;
        }

        var spoken = IntentSpokenFormatter.TruncateText($"Answered {_formatter.Scrub(row.Title)}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = ctx.Saved.Computer.Id.Value, ComputerName = mac };
    }

    private static async Task<Result<NeedsYouDecisionView>> ResolveDecisionAsync(IntentRunContext ctx, NeedsYouRowView row, CancellationToken ct)
    {
        if (row.Decision is { } inline)
        {
            return inline;
        }

        var decisionId = row.Subject?.Id ?? (row.Id.StartsWith("decision:", StringComparison.Ordinal) ? row.Id["decision:".Length..] : null);
        if (string.IsNullOrWhiteSpace(decisionId))
        {
            return new Error("INTENT-DECISION-NOT-FOUND", ErrorKind.NotFound, "That item has no decision to answer.");
        }

        var list = await ctx.Api.Decisions(ctx.Address, pending: true, item: null, ct).ConfigureAwait(false);
        if (list.IsError)
        {
            return list.Error;
        }

        var found = list.Value.Decisions.FirstOrDefault(d => string.Equals(d.Id, decisionId, StringComparison.Ordinal));
        return found is null
            ? new Error("INTENT-ITEM-GONE", ErrorKind.NotFound, "That decision is no longer pending.")
            : new NeedsYouDecisionView(found.Id, found.Question, found.FiledBy, found.Recommended, found.Options);
    }

    private static NeedsYouRowView? FindNeedsYouRow(IReadOnlyList<NeedsYouRowView> rows, string rowId)
    {
        var query = rowId.Trim();
        return rows.FirstOrDefault(r => string.Equals(r.Id, query, StringComparison.Ordinal))
            ?? rows.FirstOrDefault(r => string.Equals(r.Decision?.Id, query, StringComparison.Ordinal))
            ?? rows.FirstOrDefault(r => string.Equals(r.Subject?.Id, query, StringComparison.Ordinal));
    }

    private static string? ResolveDecisionOption(NeedsYouDecisionView decision, string input)
    {
        var query = input.Trim();
        var match = decision.Options.FirstOrDefault(o => string.Equals(o.Id, query, StringComparison.OrdinalIgnoreCase))
            ?? decision.Options.FirstOrDefault(o => string.Equals(o.Label.Trim(), query, StringComparison.OrdinalIgnoreCase));
        return match?.Id;
    }
}
