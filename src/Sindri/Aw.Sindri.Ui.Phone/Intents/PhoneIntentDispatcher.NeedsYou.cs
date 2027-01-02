using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Needs You read and live server-verified HighRisk == false answer handlers.</summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal sealed partial class PhoneIntentDispatcher
#pragma warning restore MA0182
{
    private Task<IntentResponse> HandleCheckNeedsYouAsync(IntentRequest request, CancellationToken cancellationToken) =>
        ExecuteReadAsync(
            "CheckNeedsYou",
            request.ComputerId,
            static (ctx, ct) => ctx.Api.NeedsYou(ctx.Address, ct),
            (list, ctx) => _formatter.FormatNeedsYou(list.Rows, ctx.Saved.Computer.Id.Value, ctx.Saved.Computer.Name, ctx.MultipleComputers),
            cancellationToken);

    private async Task<IntentResponse> HandleAnswerNeedsYouAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        if (TrimOrNull(request.RowId) is null
            || (TrimOrNull(request.Choice) is null && TrimOrNull(request.Text) is null))
        {
            return IntentResponse.Failure(PhoneIntentErrors.InvalidRequest.Code, "Specify which item to answer and what to reply.");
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
        var live = await LiveRowAsync(ctx, request.RowId!, ct).ConfigureAwait(false); // why: validated non-whitespace in HandleAnswerNeedsYouAsync
        if (live.IsError)
        {
            return live.Error;
        }

        var row = live.Value;
        if (row is null)
        {
            var gone = IntentSpokenFormatter.TruncateText($"That item is no longer waiting{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
            return IntentResponse.Failure(PhoneIntentErrors.ItemGone.Code, gone) with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        // Security invariant (D3): always verify live SSH row.HighRisk == false; null or true must open the foreground app behind IAppLock.
        if (row.HighRisk != false || row.Since > request.SeenAt)
        {
            var title = _formatter.Scrub(row.Title);
            var prompt = IntentSpokenFormatter.TruncateText($"Open Sindri to confirm {title}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
            return IntentResponse.Foreground(row.HighRisk != false ? "high_risk" : "question_changed", prompt, "needs_you", row.Id) with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        return await SubmitLowRiskAnswerAsync(ctx, row, request, mac, ct).ConfigureAwait(false);
    }

    // A notification names its card; Siri and the list name the row.
    private static async Task<Result<NeedsYouRowView?>> LiveRowAsync(IntentRunContext ctx, string id, CancellationToken ct)
    {
        var live = await ctx.Api.NeedsYou(ctx.Address, ct).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        return FindNeedsYouRow(live.Value.Rows, id) is null && id.StartsWith("crd_", StringComparison.Ordinal)
            ? await CardQuestion.Find(ctx.Api, ctx.Address, id, live.Value.Rows, ct).ConfigureAwait(false)
            : FindNeedsYouRow(live.Value.Rows, id);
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

        var choice = TrimOrNull(request.Choice);
        var text = TrimOrNull(request.Text);
        var optionId = ResolveDecisionOption(decision.Value, choice ?? text ?? string.Empty);
        if (optionId is null)
        {
            return IntentResponse.Failure(PhoneIntentErrors.InvalidChoice.Code, PhoneIntentErrors.InvalidChoice.Title) with
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                ComputerName = mac,
            };
        }

        var note = choice is not null ? text : null;
        var decided = await ctx.Api.Decide(ctx.Address, decision.Value.Id, new DecideRequest(optionId, note), ct).ConfigureAwait(false);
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
        if (!QuestionRowId.TryParse(row, out var target))
        {
            return IntentResponse.Failure(PhoneIntentErrors.InvalidRequest.Code, "That question can't be answered headlessly.");
        }

        var text = TrimOrNull(request.Text);
        var choice = TrimOrNull(request.Choice) ?? row.Choices?.FirstOrDefault(c => string.Equals(c.Trim(), text, StringComparison.OrdinalIgnoreCase));
        if (choice is null && row is { TakesText: false, Choices.Count: > 0 })
        {
            return IntentResponse.Failure(PhoneIntentErrors.InvalidChoice.Code, PhoneIntentErrors.InvalidChoice.Title);
        }

        var body = choice is not null
            ? new AnswerQuestionBodyView(Text: null, Item: target.Item, Choice: choice, Ask: request.Ask ?? row.Ask)
            : new AnswerQuestionBodyView(Text: text, Item: target.Item, Choice: null, Ask: request.Ask ?? row.Ask);
        var answered = await ctx.Api.AnswerQuestion(ctx.Address, target.Run, target.Node, body, ct).ConfigureAwait(false);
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
            return PhoneIntentErrors.DecisionNotFound.With(PhoneIntentErrors.DecisionNotFound.Title);
        }

        var list = await ctx.Api.Decisions(ctx.Address, pending: true, item: null, ct).ConfigureAwait(false);
        if (list.IsError)
        {
            return list.Error;
        }

        var found = list.Value.Decisions.FirstOrDefault(d => string.Equals(d.Id, decisionId, StringComparison.Ordinal));
        return found is null
            ? PhoneIntentErrors.ItemGone.With("That decision is no longer pending.")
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
