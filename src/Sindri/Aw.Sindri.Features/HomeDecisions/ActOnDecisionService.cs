using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The owner settles a decision from Home (issue 5251): accept what is recommended, choose an option or write an answer, ask for a clarification, or put it off. The decision is read again here and refused when
/// anything the person read moved: the question, its evidence or head, or its board card. An answer goes out through <see cref="QuestionDelivery"/>, which checks the question once more right before it is sent.
/// </summary>
/// <param name="view">The Home rows.</param>
/// <param name="asks">Reads the decision as it is now.</param>
/// <param name="answers">Checks the caller, then delivers an answer.</param>
/// <param name="marks">Records the act on the row.</param>
/// <param name="metaAnswers">Writes the answer to a lane's question back to aw-meta.</param>
/// <param name="callers">Who acts.</param>
/// <param name="clock">Bounds a snooze time.</param>
internal sealed class ActOnDecisionService(IHomeViewReader view, DecisionAsks asks, CallerAnswers answers, DecisionMarks marks, MetaQuestionWriteBack metaAnswers, ICallerContextAccessor callers, TimeProvider clock)
    : IService<ActOnDecisionRequest, ActOnDecisionResponse>
{
    private const int SnoozeDays = 365;
    private const string ReadAgain = "nothing was sent (fix: read the decision again)";
    private static readonly HashSet<string> _actions = new([AskEffects.Accept, AskEffects.Choose, AskEffects.Clarify, AskEffects.Defer], StringComparer.Ordinal);
    private static readonly HashSet<string> _answerActions = new([AskEffects.Accept, AskEffects.Choose], StringComparer.Ordinal);

    public async ValueTask<Result<ActOnDecisionResponse>> Handle(ActOnDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "settling a decision") is { } refused)
        {
            return refused;
        }

        var row = await view.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is null)
        {
            return row.IsError ? row.Error : SindriErrors.HomeNotFound.With($"No Home row {request.Id.Value}.");
        }

        if (row.Value.Decision is not { } decision)
        {
            return SindriErrors.HomeActionRefused.With($"{request.Id.Value} is not a decision; there is nothing to settle (fix: open the row)");
        }

        var now = await asks.Snapshot(row.Value, decision, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            return now.Error;
        }

        if ((Stale(request.Expect, now.Value) ?? Unused(request, now.Value.Ask)) is { } wrong)
        {
            return wrong;
        }

        var action = request.Action ?? string.Empty;
        return action switch
        {
            AskEffects.Accept or AskEffects.Choose => await Answer(request, row.Value, now.Value, cancellationToken).ConfigureAwait(false),
            AskEffects.Clarify => await Clarify(request, row.Value, now.Value.Ask, cancellationToken).ConfigureAwait(false),
            AskEffects.Defer => await Defer(request, row.Value, now.Value.Ask, cancellationToken).ConfigureAwait(false),
            _ => SindriErrors.HomeActionRefused.With($"an action is accept, choose, clarify or defer, not '{SafeText.Line(SafeText.Escape(action), 40)}'"),
        };
    }

    // What moved since the person read the decision, the most telling first; null when nothing did.
    private static Error? Stale(DecisionExpect? seen, DecisionSnapshot now)
    {
        if (seen is not { Ask: { } ask, Evidence: { } evidence })
        {
            return SindriErrors.HomeVersionMissing.With("the act names no version of what you saw (fix: send ask.expect of GET /sindri/home/rows/{id} back as 'expect')");
        }

        if (now.Closed is { } closed)
        {
            return SindriErrors.HomeDecisionClosed.With($"{closed} Nothing was sent (fix: open the run to see what it did)");
        }

        if (!string.Equals(ask, now.Ask.Expect.Ask, StringComparison.Ordinal))
        {
            return SindriErrors.HomeAskSuperseded.With($"the question was asked again since you read it; {ReadAgain}");
        }

        if (!string.Equals(evidence, now.Ask.Expect.Evidence, StringComparison.Ordinal))
        {
            return SindriErrors.HomeEvidenceMoved.With($"the evidence or the head commit changed since you read it; {ReadAgain}");
        }

        return string.Equals(seen.Card, now.Ask.Expect.Card, StringComparison.Ordinal)
            ? null
            : SindriErrors.HomeCardMoved.With($"the card was {seen.Card ?? "none"} when you read it and is {now.Ask.Expect.Card ?? "none"} now; {ReadAgain}");
    }

    // why: a field the action does not use holds something the person meant, so it is never dropped without a word; a decision that takes no answer at all says that first
    private static Error? Unused(ActOnDecisionRequest request, HomeAsk ask)
    {
        if (request.Action is not { } action || SkipsUnusedCheck(action, ask))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(request.Choice) && !string.Equals(action, AskEffects.Choose, StringComparison.Ordinal))
        {
            return Extra("choice", action, "send 'choose' to pick an option, or leave 'choice' out");
        }

        if (!string.IsNullOrWhiteSpace(request.Text) && !TakesText(action, ask))
        {
            return Extra("text", action, "send 'clarify' to ask something, or leave 'text' out");
        }

        return request.Until is not null && !string.Equals(action, AskEffects.Defer, StringComparison.Ordinal)
            ? Extra("until", action, "send 'defer' to put the decision off, or leave 'until' out")
            : null;
    }

    private static bool SkipsUnusedCheck(string action, HomeAsk ask) =>
        !_actions.Contains(action) || (_answerActions.Contains(action) && ask.CannotAnswer is not null);

    private static bool TakesText(string action, HomeAsk ask) =>
        string.Equals(action, AskEffects.Clarify, StringComparison.Ordinal)
        || (string.Equals(action, AskEffects.Choose, StringComparison.Ordinal) && ask.TakesText);

    private static Error Extra(string field, string action, string fix) =>
        SindriErrors.HomeActionRefused.With($"'{action}' does not use '{field}' here; nothing was sent (fix: {fix})");

    private async ValueTask<Result<ActOnDecisionResponse>> Answer(ActOnDecisionRequest request, HomeRow row, DecisionSnapshot now, CancellationToken cancellationToken)
    {
        if (now.Question is null && now.Ask.CannotAnswer is null && MetaQuestionRef.Of(row.Decision) is { } lane)
        {
            return await AnswerLane(request, row, now.Ask, lane, cancellationToken).ConfigureAwait(false);
        }

        if (now is not { Ask.CannotAnswer: null, Question: { Payload: { } payload } question })
        {
            return SindriErrors.HomeActionRefused.With(now.Ask.CannotAnswer ?? "Sindri can't answer this decision yet (fix: answer it where it was asked).");
        }

        var picked = string.Equals(request.Action, AskEffects.Accept, StringComparison.Ordinal) ? Recommended(payload.Recommended) : Chosen(request, now.Ask.Options, payload);
        if (picked.IsError)
        {
            return picked.Error;
        }

        var delivered = await answers.Deliver(BuildAnswer(payload, picked.Value), question.Sequence, cancellationToken).ConfigureAwait(false);
        if (delivered.IsError)
        {
            return delivered.Error;
        }

        await MarkAnswered(row).ConfigureAwait(false);
        return Did(request, now.Ask, string.Equals(request.Action, AskEffects.Choose, StringComparison.Ordinal) ? request.Choice : null, delivered.Value, until: null);
    }

    // A lane's question: only the owner's own words answer it ('accept' has nothing recommended to accept), and aw-meta takes them through its own command.
    private async ValueTask<Result<ActOnDecisionResponse>> AnswerLane(ActOnDecisionRequest request, HomeRow row, HomeAsk ask, MetaQuestionRef lane, CancellationToken cancellationToken)
    {
        if (string.Equals(request.Action, AskEffects.Accept, StringComparison.Ordinal))
        {
            return SindriErrors.HomeActionRefused.With("nothing is recommended for this decision (fix: choose it with your answer in 'text')");
        }

        var written = await metaAnswers.Answer(lane, request.Text?.Trim(), cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        await MarkAnswered(row).ConfigureAwait(false);
        return Did(request, ask, option: null, request.Text?.Trim(), until: null);
    }

    private GraphAnswer BuildAnswer(WorkflowQuestionPayload payload, string picked)
    {
        var choices = payload.Choices.Contains(picked, StringComparer.Ordinal);
        return new GraphAnswer(payload.Run, payload.Node, choices ? null : picked, choices ? picked : null, By()) { Item = payload.Item };
    }

    // why: the run has the answer, so a failed write or shutdown signal here is no failure of the act; a muted row stays muted per HomeDecisionReconcile
    private async ValueTask MarkAnswered(HomeRow row)
    {
        if (row.State == HomeState.Muted)
        {
            return;
        }

        var surface = row.Decision?.Surfaces.FirstOrDefault(static s => string.Equals(s.Source, WorkflowQuestionSource.SourceName, StringComparison.Ordinal) || string.Equals(s.Source, MetaOwnerQueueSource.SourceName, StringComparison.Ordinal));
        if (surface is not null)
        {
            _ = await marks.Answered(row, surface, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static Result<string> Recommended(string? recommended) => recommended is null
        ? SindriErrors.HomeActionRefused.With("nothing is recommended for this decision (fix: choose an option or write an answer)")
        : recommended;

    // The answer the person chose, as the question itself words it: the options they read are cleaned, the run wants its own.
    private static Result<string> Chosen(ActOnDecisionRequest request, IReadOnlyList<string> shown, WorkflowQuestionPayload payload)
    {
        var choices = payload.Choices;
        if (choices.Count == 0)
        {
            return request.Choice is null
                ? Typed(request.Text)
                : SindriErrors.HomeActionRefused.With("this question has no options (fix: send the answer as 'text')");
        }

        if (payload.FreeText && request.Choice is null && !string.IsNullOrWhiteSpace(request.Text))
        {
            return Typed(request.Text);
        }

        var matches = request.Choice is { } choice ? choices.Where((_, at) => string.Equals(shown[at], choice, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).Take(2).ToList() : [];
        return matches.Count == 1
            ? matches[0]
            : SindriErrors.HomeActionRefused.With($"the answer must be exactly one of the options (fix: send 'choice' as one of: {string.Join(", ", shown)})");
    }

    private static Result<string> Typed(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return SindriErrors.HomeTextLength.With("the answer is empty (fix: write it in 'text')");
        }

        return text.Length > QuestionDelivery.AnswerMax
            ? SindriErrors.HomeTextLength.With(string.Create(CultureInfo.InvariantCulture, $"an answer is at most {QuestionDelivery.AnswerMax} characters, not {text.Length} (fix: shorten 'text')"))
            : text;
    }

    private async ValueTask<Result<ActOnDecisionResponse>> Clarify(ActOnDecisionRequest request, HomeRow row, HomeAsk ask, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length is 0 or > DecisionMarks.ClarifyMax)
        {
            return SindriErrors.HomeTextLength.With(string.Create(CultureInfo.InvariantCulture, $"a clarification is 1 to {DecisionMarks.ClarifyMax} characters, not {text.Length} (fix: write what you want to know in 'text')"));
        }

        var kept = await marks.Clarified(row, ask.Expect.Ask, text, By(), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : Did(request, ask, option: null, answer: null, until: null);
    }

    private async ValueTask<Result<ActOnDecisionResponse>> Defer(ActOnDecisionRequest request, HomeRow row, HomeAsk ask, CancellationToken cancellationToken)
    {
        if (row.State == HomeState.Muted)
        {
            return SindriErrors.HomeActionRefused.With("the row is muted, so there is nothing to put off (fix: unmute it first)");
        }

        var now = clock.GetUtcNow();
        if (request.Until is not { } until || until <= now || until > now.AddDays(SnoozeDays))
        {
            return SindriErrors.HomeSnoozeTime.With(string.Create(CultureInfo.InvariantCulture, $"a decision is put off until a time in the next {SnoozeDays} days (fix: send 'until' as an RFC 3339 time after {now:O})"));
        }

        var snoozed = await marks.Snoozed(row, until, cancellationToken).ConfigureAwait(false);
        return snoozed.IsError ? snoozed.Error : Did(request, ask, option: null, answer: null, until);
    }

    // The act's answer says the very effect the read previewed.
    private static ActOnDecisionResponse Did(ActOnDecisionRequest request, HomeAsk ask, string? option, string? answer, DateTimeOffset? until)
    {
        var action = request.Action ?? string.Empty;
        var effect = ask.Effects.FirstOrDefault(e => string.Equals(e.Action, action, StringComparison.Ordinal) && (option is null || string.Equals(e.Option, option, StringComparison.Ordinal)));
        return new ActOnDecisionResponse(request.Id, action, effect?.Effect ?? string.Empty, ask.Target, answer, until);
    }

    private string By() => callers.Current?.Actor ?? "service:host";
}
