using System.Text;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the first message of a card's agent holds beside the card: this message, and the ones of agents and starts that it replaces.</summary>
/// <param name="Typed">The words, in the order they were sent.</param>
/// <param name="Requests">The request ids the first message holds.</param>
internal sealed record CardOpeningWords(string Typed, IReadOnlyList<string> Requests)
{
    private const string Owner = "The owner adds: ";

    /// <summary>Whether words of an earlier agent or start of the card still wait, beside this request.</summary>
    internal static bool Earlier(IReadOnlyList<CardWake> open, string request, IReadOnlyList<LaunchId> ids, IReadOnlySet<string> linked)
    {
        var own = ids.Select(static i => i.Value).ToHashSet(StringComparer.Ordinal);
        return open.Any(w => w.State == CardWakeState.Waiting && !string.Equals(w.Request, request, StringComparison.Ordinal) && w.Payload.Length > 0 && Held(w, own, linked));
    }

    /// <summary>This message among the waiting ones written for an earlier agent or start of the card.</summary>
    /// <param name="open">The card's open messages, oldest first.</param>
    /// <param name="message">The message.</param>
    /// <param name="ids">The ids of the card's own launches up to this one.</param>
    /// <param name="linked">The session ids the card links; a resume's launch is one of them.</param>
    internal static CardOpeningWords Of(IReadOnlyList<CardWake> open, NewCardWake message, IReadOnlyList<LaunchId> ids, IReadOnlySet<string> linked)
    {
        var own = ids.Select(static i => i.Value).ToHashSet(StringComparer.Ordinal);
        var all = open.Where(w => w.State == CardWakeState.Waiting && !w.Failed && (w.Request == message.Request || Held(w, own, linked)))
            .Select(static w => (w.Request, w.Payload, w.Source))
            .ToList();
        if (!all.Exists(m => m.Request == message.Request))
        {
            all.Add((message.Request, message.Payload, message.Source));
        }

        var typed = new StringBuilder();
        var person = false;
        foreach (var (_, payload, source) in all.Where(static m => m.Payload.Length > 0))
        {
            var mine = CardWakeSentences.IsPerson(source);
            _ = typed.Append(typed.Length > 0 ? " " : string.Empty);
            // why: an agent's line names its sender in front; only a person's words may stand behind "The owner adds"
            _ = typed.Append(mine && !person ? Owner : string.Empty).Append(payload);
            person = mine;
        }

        return new(typed.ToString(), [.. all.Select(static m => m.Request)]);
    }

    // why: a column's line runs only as a whole message, so it never goes into prose
    private static bool Held(CardWake wake, HashSet<string> own, IReadOnlySet<string> linked) =>
        wake.Source != CardColumnLines.Source && wake.Launch is { } aimed && (own.Contains(aimed) || linked.Contains(LaunchSessionName.For(LaunchId.From(aimed))));
}
