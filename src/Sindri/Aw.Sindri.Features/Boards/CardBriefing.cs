using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Decides which text brings the brief of a card's column to its agent (issue 6858, docs/teams/linux/seams.md "The brief of a column"): each skill line, and in a column
/// without a skill the next text, once. A brief that can't be read, written or recorded never holds a text back.
/// </summary>
internal sealed partial class CardBriefing(ICardColumnBrief briefs, CardReplyTargets targets, ILaunchFiles files, CardBriefRecords records, ITextScrubber scrubber, ILogger<CardBriefing> logger)
{
    /// <summary>The brief for a column's line, when the line is of the card's current stay.</summary>
    internal async ValueTask<CardBrief?> ForLine(BoardCardDetail card, string stamp, CancellationToken cancellationToken) =>
        await Read(card, cancellationToken).ConfigureAwait(false) is { HasSkill: true } brief && string.Equals(CardColumnLines.StampOf(new CardColumnEntry(brief.Column, brief.Entry)), stamp, StringComparison.Ordinal)
            ? Text(brief)
            : null;

    /// <summary>The brief for any other text to a running agent.</summary>
    internal async ValueTask<CardBrief?> ForText(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken)
    {
        if (!files.ReportsTurnEnds(launch) || await Untold(card, cancellationToken).ConfigureAwait(false) is not { } brief)
        {
            return null;
        }

        // why: a workflow step's agent works for its step, not for the column
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        var told = own.IsError ? own.Error : await records.Has(card.Card.Id, brief.Entry, cancellationToken).ConfigureAwait(false);
        if (told.IsError)
        {
            LogUnread(logger, told.Error.Code);
            return null;
        }

        return own.Value.Launch == launch && !told.Value ? Text(brief) : null;
    }

    /// <summary>The brief for the first message of a new agent. It has seen none yet, so an earlier agent's doesn't count.</summary>
    /// <param name="card">The card.</param>
    /// <param name="line">The stamp of the column's line when that is the whole message, else null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<CardBrief?> ForOpening(BoardCardDetail card, string? line, CancellationToken cancellationToken) =>
        line is not null ? await ForLine(card, line, cancellationToken).ConfigureAwait(false)
        : await Untold(card, cancellationToken).ConfigureAwait(false) is { } brief ? Text(brief) : null;

    /// <summary>Puts the brief beside the text that is typed next; a text without one takes an older brief away.</summary>
    internal bool Put(LaunchId launch, string prompt, CardBrief? brief) => files.Brief(launch, prompt, brief?.Text);

    /// <inheritdoc cref="CardBriefRecords.Went"/>
    internal ValueTask Went(BoardCardId card, LaunchId launch, CardBrief? brief) => records.Went(card, launch, brief);

    // the brief of a column without a skill that has something to say
    private async ValueTask<CardColumnBrief?> Untold(BoardCardDetail card, CancellationToken cancellationToken) =>
        await Read(card, cancellationToken).ConfigureAwait(false) is { HasSkill: false } brief && (brief.Guidance is not null || brief.Workflows.Count > 0) ? brief : null;

    private async ValueTask<CardColumnBrief?> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        if (card.Card.HandsOff || card.Card.Archived)
        {
            return null;
        }

        var brief = await briefs.Current(card, cancellationToken).ConfigureAwait(false);
        if (brief.IsError)
        {
            LogUnread(logger, brief.Error.Code);
            return null;
        }

        return brief.Value;
    }

    private CardBrief Text(CardColumnBrief brief) => new(ColumnBriefText.Of(brief, scrubber.Scrub), brief.Entry, Once: !brief.HasSkill);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The brief of a card's column was left out: {Code}")]
    private static partial void LogUnread(ILogger logger, string code);
}
