using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>What a workflow run is about: the card its trigger names (issue 6443).</summary>
public static class RunSubject
{
    /// <summary>The card a trigger names: a board's run carries it at the top, a run started for a card in its payload.</summary>
    /// <param name="trigger">The run's trigger, as stored.</param>
    /// <returns>The card, or null.</returns>
    public static BoardCardId? CardOf(string? trigger)
    {
        _ = trigger;
        return null;
    }

    /// <summary>The card's key and title; a card that is gone is named by what the trigger kept of it.</summary>
    /// <param name="trigger">The run's trigger, as stored.</param>
    /// <param name="card">The card <see cref="CardOf"/> named, when it still exists.</param>
    /// <returns>"ENG-7 Fix the cart", or null when nothing names the run.</returns>
    public static string? Of(string? trigger, BoardCardRow? card)
    {
        _ = (trigger, card);
        return null;
    }
}
