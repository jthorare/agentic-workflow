using System.Text;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Decisions;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Kernel.Json;

namespace Aw.Judge.Core.Evaluation;

/// <summary>The evaluator's writes: decision rows and failure rows, all best effort.</summary>
public sealed partial class QuestionEvaluator
{
    private async ValueTask<EvaluationOutcome> Escalate<TInput>(
        QuestionDefinition<TInput> question, EvaluationRun run, string reasonCode, DecisionOutcome outcome, CancellationToken cancellationToken)
        where TInput : class
    {
        var settlement = new Settlement
        {
            Outcome = outcome,
            ReasonCode = reasonCode,
            ChainPosition = run.Skipped.Count,
            Probabilities = run.UndecidedProbabilities,
            Reasons = run.Note is null ? null : new JsonArray(run.Note),
        };
        // Once the input validated, the row holds the record (its declared fields), as a decided row does; before that
        // (disabled, invalid) it holds what the caller sent.
        await Record(question, run, settlement, run.Input ?? run.RawInput, cancellationToken).ConfigureAwait(false);
        return question.ReportsTrace
            ? new EscalatedOutcome(reasonCode) { Id = run.Id, Probabilities = run.UndecidedProbabilities, StderrLines = run.Lines }
            : new EscalatedOutcome(reasonCode) { StderrLines = run.Lines };
    }

    private async ValueTask<EvaluationOutcome> Settle<TInput>(
        QuestionDefinition<TInput> question, EvaluationRun run, Settlement settlement, JsonObject? extra, CancellationToken cancellationToken)
        where TInput : class
    {
        await Record(question, run, settlement with { Reasons = extra?[ResolutionCheckQuestion.Reasons] }, run.Input, cancellationToken).ConfigureAwait(false);
        // why: a settlement that decides always carries its decision (Rule and Decided set it).
        var decision = settlement.Decision!;
        // why: a settlement that decides always names who decided.
        var model = settlement.Provider!.Value;
        return new DecidedOutcome(decision, settlement.Confidence, model, settlement.ReasonCode, run.Id)
        {
            Extra = Declared(extra, question.ExtraProperties),
            Probabilities = question.ReportsTrace ? settlement.DecidingProbabilities : null,
            StderrLines = run.Lines,
        };
    }

    // Only the fields the question declares ride back to the caller; anything else a provider sent is dropped.
    private static JsonObject? Declared(JsonObject? extra, IReadOnlyDictionary<string, JsonObject>? declared)
    {
        if (extra is null || declared is null)
        {
            return null;
        }

        var kept = new JsonObject(extra.Where(pair => declared.ContainsKey(pair.Key)).Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone())));
        return kept.Count == 0 ? null : kept;
    }

    // Storage fails open: the outcome stands whatever happens here, and a failed write is itself a judge failure.
    private async ValueTask Record<TInput>(
        QuestionDefinition<TInput> question, EvaluationRun run, Settlement settlement, JsonNode? input, CancellationToken cancellationToken)
        where TInput : class
    {
        // A question that keeps no input text stores its own form, and never the caller's raw input, even for a call that
        // escalated before it validated.
        var stored = run.StoredInput ?? (question.StoredForm is null ? WithImageRows(input, run, settlement.ProviderColumn) : new JsonObject { ["input"] = "not kept" });
        var decision = new DecisionRecord
        {
            Id = run.Id,
            Ts = run.Ts,
            Question = question.Name,
            ContentClass = ContentClasses.Name(question.ContentClass),
            Provider = settlement.ProviderColumn,
            Decision = settlement.Decision,
            Confidence = settlement.Confidence,
            ReasonCode = settlement.ReasonCode,
            LatencyMs = settlement.LatencyMs,
            InputDigest = InputJson.Digest(input, json),
            ChainPosition = settlement.ChainPosition,
            Skipped = [.. run.Skipped],
            Outcome = settlement.Outcome,
            Usage = settlement.Usage,
            HookCall = run.HookCall,
            Details = new DecisionDetails
            {
                // Redact the parsed values first, then cap, so a secret cut at the cap can't survive.
                InputJson = InputCap.Write(redactor.Redact(stored), InputCap.MaxChars, json),
                Reasons = StoredReasons(settlement.Reasons),
                Probabilities = settlement.Probabilities,
                RulesOpinion = settlement.RulesOpinion,
                Agreement = settlement.Agreement,
                SessionId = run.SessionId,
                SentImages = ScaledOnly(run.ReadImages, settlement.SentImages),
            },
        };
        var written = await log.Record(decision, cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            await Fail(question.Name, settlement.ProviderColumn, EvaluationReasons.DecisionWriteFailed, cancellationToken).ConfigureAwait(false);
        }
    }

    // What was sent for each image that went smaller than it was read; null when nothing was (or no provider sent images).
    private static List<Images.ImageSize?>? ScaledOnly(IReadOnlyList<Images.ImageSize> read, IReadOnlyList<Images.ImageSize>? sent)
    {
        if (sent is null || sent.Count != read.Count)
        {
            return null;
        }

        var scaled = read.Select((size, i) => sent[i] == size ? null : sent[i]).ToList();
        return scaled.Exists(static size => size is not null) ? scaled : null;
    }

    // The model's reasons, redacted then capped like the input; null when the answer carried none.
    private IReadOnlyList<string>? StoredReasons(JsonNode? reasons)
    {
        if (reasons is not JsonArray)
        {
            return null;
        }

        var capped = JsonNode.Parse(InputCap.Write(redactor.Redact(reasons), InputCap.MaxChars, json));
        return capped is JsonArray array
            ? [.. array.OfType<JsonValue>().Select(static v => v.TryGetValue<string>(out var text) ? text : null).OfType<string>()]
            : [capped?.ToJsonString() ?? ""];   // over the cap even with cut strings: the stub object, kept as one line
    }

    private ValueTask Fail(string question, ProviderName provider, string reasonCode, CancellationToken cancellationToken) =>
        Fail(question, ProviderNames.Name(provider), reasonCode, cancellationToken);

    // A failed failure write has nothing left to fall back to; the caller already fails open.
    private async ValueTask Fail(string question, string provider, string reasonCode, CancellationToken cancellationToken) =>
        _ = await log.RecordFailure(new FailureRecord(clock.GetUtcNow(), question, provider, reasonCode), cancellationToken).ConfigureAwait(false);

    // What the providers see of the question: for one that shortens its fields, a second prompt from a redacted copy of the input.
    // run.Input is the same record as JSON. Null when the redacted copy doesn't read back as one: a redactor that replaced a
    // value which isn't a text.
    private QuestionRef? Reference<TInput>(QuestionDefinition<TInput> question, TInput input, EvaluationRun run)
        where TInput : class
    {
        var reference = question.ToRef(input);
        if (!question.RedactsBeforePrompt)
        {
            return reference;
        }

        var copy = AwJson.Deserialize<TInput>(Encoding.UTF8.GetBytes(InputJson.Write(redactor.Redact(run.Input), json)), json);
        if (copy.IsError)
        {
            return null;
        }

        var safe = question.ToRef(copy.Value);
        return reference with { RedactedPrompt = safe.Prompt, PromptWithoutInput = safe.PromptWithoutInput };
    }
}
