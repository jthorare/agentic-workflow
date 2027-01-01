using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Features.SubmitPullReview;

/// <summary>Appends the 'review.submitted' audit event, keyed by the review's idempotency marker and outcome so a retry after 'unsure' records the confirmed outcome.</summary>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the audit event.</param>
/// <param name="events">Builds the ledger entry.</param>
/// <param name="logger">Logs if appending the audit row fails after a forge call.</param>
internal sealed partial class ReviewSubmittedRecorder(HeldLease held, ILedgerStore ledger, EventFactory events, ILogger<ReviewSubmittedRecorder>? logger = null)
{
    private readonly HeldLease _held = held;
    private readonly ILogger _logger = logger ?? NullLogger<ReviewSubmittedRecorder>.Instance;

    internal bool HasLease => _held.Current is not null;

    internal async ValueTask Record(ReviewSubmitted payload, string marker, CancellationToken cancellationToken)
    {
        if (_held.Current is not { } grant)
        {
            LogAppendFailed(_logger, payload.Pull, payload.Outcome, SindriErrors.NotRunning.Code);
            return;
        }

        var entry = events.Entry(EventTypes.ReviewSubmitted, payload, $"{EventTypes.ReviewSubmitted}:{marker}:{payload.Outcome}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            LogAppendFailed(_logger, payload.Pull, payload.Outcome, appended.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The pull request review for {Pull} ({Outcome}) was not recorded in the ledger ({Code})")]
    private static partial void LogAppendFailed(ILogger logger, string pull, string outcome, string code);
}
