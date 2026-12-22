using System.Globalization;
using Aw.Sindri.Core.HomeReads;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Says what each action on a decision would do and to what (issue 5251): the preview a person reads before the act, and the words its answer repeats.</summary>
internal static class AskEffects
{
    internal const string Accept = "accept";
    internal const string Choose = "choose";
    internal const string Clarify = "clarify";
    internal const string Defer = "defer";

    /// <summary>The effects of the actions that apply to <paramref name="ask"/> now.</summary>
    /// <param name="ask">The ask, its target filled in.</param>
    /// <param name="open">Whether the decision still takes an act.</param>
    /// <param name="canDefer">Whether the row can be deferred (false when muted).</param>
    /// <returns>One per action, and for 'choose' one per option; none on a closed decision.</returns>
    internal static IReadOnlyList<HomeAskEffect> Of(HomeAsk ask, bool open, bool canDefer = true)
    {
        if (!open)
        {
            return [];
        }

        var where = Where(ask.Target);
        var effects = new List<HomeAskEffect>();
        if (ask.CannotAnswer is null)
        {
            if (ask.Recommended is { } recommended)
            {
                effects.Add(new HomeAskEffect(Accept, recommended, Sends(recommended, where)));
            }

            effects.AddRange(ask.Options.Select(o => new HomeAskEffect(Choose, o, Sends(o, where))));
            if (ask.TakesText)
            {
                effects.Add(new HomeAskEffect(Choose, Option: null, $"Sends your text as the answer to {where}. {Goes(ask)}"));
            }
        }

        effects.Add(new HomeAskEffect(Clarify, Option: null, $"Keeps what you ask with this decision. Nothing is sent to {where}, and the question stays open."));
        if (canDefer)
        {
            effects.Add(new HomeAskEffect(Defer, Option: null, $"Takes this decision off Home until the time you pick. Nothing is sent to {where}.{Deadline(ask)}"));
        }

        return effects;
    }

    private static string Sends(string answer, string where) => $"Answers \"{answer}\" to {where}. The run goes on with it.";

    // why: an answer to a lane's question is not a run's; aw-meta carries it to the lane
    private static string Goes(HomeAsk ask) => ask.Target.Run is null ? "aw-meta relays it to the lane." : "The run goes on with it.";

    // why: a snooze does not stop the question's own clock, so the person has to see that it may be answered without them
    private static string Deadline(HomeAsk ask) => ask.ExpiresAt is { } until
        ? $" It stops waiting at {until:u} and then answers {(ask.Default is { } fallback ? $"\"{fallback}\"" : "with nothing")}."
        : string.Empty;

    private static string Where(HomeAskTarget target)
    {
        var question = target.Run is not { } run
            ? $"question {target.Ref} of {target.Source}"
            : $"'{target.Node?.Value}'{(target.LoopItem is { } at ? string.Create(CultureInfo.InvariantCulture, $" (loop item {at})") : string.Empty)} of run {run.Value}";
        var about = new[] { ("item", target.WorkItem), ("branch", target.Branch), ("card", target.Card?.Value) }
            .Where(static a => a.Item2 is not null).Select(static a => $"{a.Item1} {a.Item2}").ToList();
        return about.Count == 0 ? question : $"{question} ({string.Join(", ", about)})";
    }
}
