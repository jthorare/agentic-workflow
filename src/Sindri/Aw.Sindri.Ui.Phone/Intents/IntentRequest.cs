namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>UTF-8 JSON request envelope accepted across the C ABI boundary by <see cref="IntentBridgeMarshaling"/>.</summary>
/// <param name="Intent">The intent name: 'TellMate', 'CheckNeedsYou', 'AnswerNeedsYou', 'CheckReviews', 'CheckBoardStatus', 'AddBoardCard', 'StartAgent', or 'OpenSindri'.</param>
public sealed record IntentRequest(string Intent)
{
    /// <summary>Gets the optional target saved computer id or name; null defaults to the last-active paired Mac.</summary>
    public string? ComputerId { get; init; }

    /// <summary>Gets the message text for 'TellMate' or free-text answer for 'AnswerNeedsYou'.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the target Needs You row or decision id for 'AnswerNeedsYou'.</summary>
    public string? RowId { get; init; }

    /// <summary>Gets the selected option id or label for 'AnswerNeedsYou'.</summary>
    public string? Choice { get; init; }

    /// <summary>Gets the question version token for workflow questions in 'AnswerNeedsYou'.</summary>
    public long? Ask { get; init; }

    /// <summary>Gets the board id or spoken board name for 'CheckBoardStatus' or 'AddBoardCard'.</summary>
    public string? Board { get; init; }

    /// <summary>Gets the card title for 'AddBoardCard'.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the optional target column for 'AddBoardCard'.</summary>
    public string? Column { get; init; }

    /// <summary>Gets an explicit hands-off preference for 'AddBoardCard'.</summary>
    public bool? HandsOff { get; init; }

    /// <summary>Gets the destination tab for 'OpenSindri'.</summary>
    public string? Tab { get; init; }

    /// <summary>Gets the optional destination item or card id for 'OpenSindri'.</summary>
    public string? TargetId { get; init; }

    /// <summary>Gets an optional caller-level opt-in for unlocked headless 'TellMate' replies when 'LockOn' is enabled.</summary>
    public bool? AllowUnlockedMate { get; init; }

    /// <summary>Gets an optional idempotency UUIDv7 for 'TellMate'.</summary>
    public string? RequestId { get; init; }
}
