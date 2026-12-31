using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What a workflow run is about: the card its trigger names (issue 6443).</summary>
public static class RunSubject
{
    /// <summary>The card a trigger names: a board's run carries it at the top, a run started for a card in its payload.</summary>
    /// <param name="trigger">The run's trigger, as stored.</param>
    /// <returns>The card, or null.</returns>
    public static BoardCardId? CardOf(string? trigger)
    {
        if (BoardRunOrigin.Of(trigger) is not { } origin)
        {
            return null;
        }

        var text = Text(origin, "cardId") ?? Text(origin["payload"] as JsonObject, "cardId");
        return text is not null && BoardCardId.TryFrom(text, out var card) ? card : null;
    }

    /// <summary>The card's key and title; a card that is gone is named by what the trigger kept of it.</summary>
    /// <param name="trigger">The run's trigger, as stored.</param>
    /// <param name="card">The card <see cref="CardOf"/> named, when it still exists.</param>
    /// <returns>"ENG-7 Fix the cart", or null when nothing names the run.</returns>
    public static string? Of(string? trigger, BoardCardRow? card)
    {
        var payload = BoardRunOrigin.Of(trigger)?["payload"] as JsonObject;
        var key = card?.IssueKey ?? card?.PrimaryPr ?? Text(payload, "issueKey");
        var title = card?.Title ?? Text(payload, "title");
        var named = string.Join(' ', new[] { key, title }.Where(static part => !string.IsNullOrWhiteSpace(part)));
        return named.Length > 0 ? named : null;
    }

    /// <summary>The subject of a run, with its card read from the view. A view that can't be read leaves the card out instead of failing the read: the name is an extra on a run.</summary>
    /// <param name="views">The views, or null to name the run from the trigger alone.</param>
    /// <param name="trigger">The run's trigger, as stored.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The subject, or null.</returns>
    public static async ValueTask<string?> Read(IBoardViewReader? views, string trigger, CancellationToken cancellationToken)
    {
        BoardCardRow? card = null;
        if (views is not null && CardOf(trigger) is { } id)
        {
            var read = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
            card = read.IsSuccess ? read.Value : null;
        }

        return Of(trigger, card);
    }

    private static string? Text(JsonObject? holder, string field) =>
        holder?[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
