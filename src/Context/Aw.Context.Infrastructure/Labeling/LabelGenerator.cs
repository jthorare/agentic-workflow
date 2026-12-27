using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Labeling;

/// <summary>
/// The generate step of a labeling pass (spec §6.1 step 1, §6.2): clusters in packs sized by their real scrubbed text against the smallest prompt budget of the labeling route, asking for a number of candidate labels per cluster.
/// A model error or the token cap after some packs answered keeps their labels and marks the pass incomplete; before any answer it is the error; the cap before any cluster is named is SND-CONTEXT-042, or a note naming the fix when the model is simply not there.
/// </summary>
/// <param name="model">The model port.</param>
/// <param name="egress">Scrubs every path (and, with <paramref name="scrubLabels"/>, every label).</param>
/// <param name="budget">The prompt budget a pack is sized for.</param>
/// <param name="candidates">Labels asked for per cluster.</param>
/// <param name="scrubLabels">True when the labels go on to Jev, so a secret a model echoes into one is scrubbed too.</param>
internal sealed class LabelGenerator(IModelPort model, IEgressScrubber egress, PromptBudget budget, int candidates, bool scrubLabels)
{
    private const int AnswerTokensPerLabel = 24;

    // A Jev question beside its paths: its fixed text, and each candidate name.
    private const int PickTextChars = 160;
    private const int PickOptionChars = 25;
    private static readonly TimeSpan _callBudget = TimeSpan.FromMinutes(2);

    internal async ValueTask<Result<Generated>> Generate(IReadOnlyList<FileCluster> clusters, int maxTokens, CancellationToken cancellationToken)
    {
        var header = LabelPrompt.Header(candidates);
        var lines = clusters.OrderBy(static c => c.Id.Value, StringComparer.Ordinal).Select(c => (Cluster: c, Line: LabelPrompt.Line(c, egress)));
        var plan = LabelPacks.First(lines, static l => l.Line.Length, budget.Chars, budget.MaxItems, header.Length);
        var named = new List<(FileCluster, List<string>)>();
        var (spent, pickTokens) = (0, 0);
        foreach (var pack in plan.Packs)
        {
            var prompt = header + string.Concat(pack.Select(static l => l.Line));
            var answerCap = (pack.Count * candidates * AnswerTokensPerLabel) + 16;
            // With the pick on, a later pack also leaves room to ask Jev about everything named so far: the labels are remembered, so a later pass would never ask.
            var withPick = pickTokens + pack.Sum(l => PickTokens(l.Line));
            if (spent + Tokens(prompt) + answerCap + (spent > 0 ? withPick : 0) > maxTokens)
            {
                return new Generated(named, Complete: false, Unavailable: null, spent) { Capped = named.Count > 0, CapError = named.Count > 0 ? null : NothingNamed(maxTokens, answered: spent > 0) };
            }

            pickTokens = withPick;

            var request = new ModelRequest(ModelPurpose.Labeling, prompt, answerCap, _callBudget) { MaxPromptChars = budget.Chars };
            var answer = await model.Ask(request, cancellationToken).ConfigureAwait(false);
            if (answer.IsError)
            {
                return Failed(answer.Error, named, spent);
            }

            spent += answer.Value.InputTokens + answer.Value.OutputTokens;
            named.AddRange(LabelPrompt.Parse(answer.Value.Text, [.. pack.Select(static l => l.Cluster)], candidates, scrubLabels ? egress : null));
        }

        return new Generated(named, Complete: true, Unavailable: null, spent);
    }

    internal static int Tokens(string text) => Tokens(text.Length);

    private static int Tokens(int chars) => (chars + 3) / 4;

    private static Error NothingNamed(int maxTokens, bool answered) => ContextErrors.LabelingUnavailable.With(answered
        ? string.Create(CultureInfo.InvariantCulture, $"the model answered and named no cluster before the pass reached its {maxTokens} token cap (fix: check which agent CLI answers, or raise 'context.labeling.maxTokens' so it is asked about more clusters)")
        : string.Create(CultureInfo.InvariantCulture, $"the labeling pass would pass its {maxTokens} token cap before it named a cluster (fix: raise 'context.labeling.maxTokens' or label fewer clusters)"));

    // What asking Jev about one cluster is expected to cost; nothing when the pass asks for one label and so has no pick.
    private int PickTokens(string line) =>
        candidates <= 1 ? 0 : Tokens(line.Length + PickTextChars + ((candidates + 1) * PickOptionChars)) + LabelPickLimits.AnswerTokens;

    // The packs already answered are kept (and paid for): the pass is incomplete, the build says 'degraded: labels', and the label cache leaves only the rest to the next pass. Null when no pack answered.
    private static Generated? Partial(List<(FileCluster, List<string>)> named, int spent) =>
        named.Count > 0 || spent > 0 ? new Generated(named, Complete: false, Unavailable: null, spent) : null;

    private static Result<Generated> Failed(Error error, List<(FileCluster, List<string>)> named, int spent)
    {
        if (Partial(named, spent) is { } kept)
        {
            return kept;
        }

        // No model answered at all: the build goes on with file-derived names and says how to set one up (SND-CONTEXT-042).
        return error.Code == ContextErrors.SourceUnavailable.Code || error.Code == ContextErrors.LabelingUnavailable.Code
            ? new Generated([], Complete: false, $"no model answered: {error.Message} (fix: {LabelPass.NoModelFix})", spent)
            : error;
    }
}
