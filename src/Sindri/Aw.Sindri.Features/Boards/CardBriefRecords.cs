using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>Remembers, also across a restart, that the brief of a column without a skill went to the card's agent.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardBriefRecords(ILedgerStore ledger, EventFactory events, HeldLease held, ILogger<CardBriefRecords> logger)
{
    /// <summary>Whether the brief of this stay went already.</summary>
    internal async ValueTask<Result<bool>> Has(BoardCardId card, long entry, CancellationToken cancellationToken)
    {
        var sent = await ledger.ByKey(Key(card, entry), cancellationToken).ConfigureAwait(false);
        return sent.IsError ? sent.Error : sent.Value is not null;
    }

    /// <summary>Records that the agent got the brief of a column without a skill; nothing to do for any other.</summary>
    internal async ValueTask Went(BoardCardId card, LaunchId launch, CardBrief? brief)
    {
        if (brief is not { Once: true } || held.Current is not { } grant)
        {
            return;
        }

        var sent = new BoardColumnBriefSent(card, brief.Entry, launch);
        var recorded = await ledger.Append(events.Entry(EventTypes.BoardColumnBriefSent, sent, Key(card, brief.Entry)), grant, CancellationToken.None).ConfigureAwait(false);
        if (recorded.IsError)
        {
            LogUnrecorded(logger, recorded.Error.Code);   // the next text brings the brief once more
        }
    }

    private static string Key(BoardCardId card, long entry) => string.Create(CultureInfo.InvariantCulture, $"{EventTypes.BoardColumnBriefSent}:{card.Value}:{entry}");

    [LoggerMessage(Level = LogLevel.Warning, Message = "The brief of a card's column went out and was not recorded: {Code}")]
    private static partial void LogUnrecorded(ILogger logger, string code);
}
