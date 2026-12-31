using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>A recorded reply and how it ended.</summary>
/// <param name="Request">The recorded intent.</param>
/// <param name="Outcome">The type of the event that ended it; null while delivery is unknown or running.</param>
/// <param name="Code">The refusal's reason when it was rejected.</param>
public sealed record SavedCardReply(BoardCardReplyRequested Request, string? Outcome, string? Code)
{
    /// <summary>True when it ended as replied without proof that the agent took it.</summary>
    public bool Unconfirmed { get; init; }
}
