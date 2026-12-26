using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the first message of a card's agent holds beside the card: this message, and the ones of a start that reached nobody.</summary>
/// <param name="Typed">The words, the owner's and the phone's first.</param>
/// <param name="Person">True when a person wrote the first of them.</param>
/// <param name="Requests">The request ids the first message holds.</param>
internal sealed record CardOpeningWords(string Typed, bool Person, IReadOnlyList<string> Requests)
{
    /// <summary>This message, after the waiting ones written for this launch or an earlier one of the card.</summary>
    /// <param name="open">The card's open messages.</param>
    /// <param name="message">The message.</param>
    /// <param name="ids">The ids of the card's own launches up to this one.</param>
    internal static CardOpeningWords Of(IReadOnlyList<CardWake> open, NewCardWake message, IReadOnlyList<LaunchId> ids)
    {
        var own = ids.Select(static i => i.Value).ToHashSet(StringComparer.Ordinal);
        var all = open.Where(w => w.State == CardWakeState.Waiting && w.Request != message.Request && w.Launch is { } aimed && own.Contains(aimed))
            .Select(static w => (w.Request, w.Payload, w.Source))
            .Append((message.Request, message.Payload, message.Source)).ToList();
        // why: an agent's line names its sender in front; only a person's words may stand behind "The owner adds"
        var said = all.Where(static m => m.Payload.Length > 0).OrderByDescending(static m => CardWakeSentences.IsPerson(m.Source)).ToList();
        return new(string.Join(' ', said.Select(static m => m.Payload)), said.Count > 0 && CardWakeSentences.IsPerson(said[0].Source), [.. all.Select(static m => m.Request)]);
    }
}
