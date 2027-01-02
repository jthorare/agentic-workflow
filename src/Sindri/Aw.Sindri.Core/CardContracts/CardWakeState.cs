namespace Aw.Sindri.Core.CardContracts;

/// <summary>Where a message of a card's queue stands.</summary>
public enum CardWakeState
{
    /// <summary>Kept, not sent yet.</summary>
    Waiting,

    /// <summary>Being sent.</summary>
    Dispatched,

    /// <summary>Sent, arrival not proven. A person looks.</summary>
    Uncertain,

    /// <summary>Arrived.</summary>
    Delivered,

    /// <summary>Taken back before it was sent.</summary>
    Cancelled,

    /// <summary>Was uncertain and a person has looked.</summary>
    Released,
}
