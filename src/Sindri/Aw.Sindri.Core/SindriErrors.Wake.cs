using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The refusals of the wake call, its take back and the seat read (issue 6030; docs/teams/linux/seams.md section 1).</summary>
public static partial class SindriErrors
{
    /// <summary>SND-WAKE-001: the card already has an agent Sindri can't type into; nothing starts beside it.</summary>
    public static readonly ErrorDefinition WakeAgentUnreachable = new("SND-WAKE-001", ErrorKind.Conflict, "The card already has an agent that Sindri can't type into");

    /// <summary>SND-WAKE-002: no card holds that pull request.</summary>
    public static readonly ErrorDefinition WakeNoCardForPull = new("SND-WAKE-002", ErrorKind.NotFound, "No card holds that pull request");

    /// <summary>SND-WAKE-003: more than one card holds that pull request.</summary>
    public static readonly ErrorDefinition WakeManyCardsForPull = new("SND-WAKE-003", ErrorKind.Conflict, "More than one card holds that pull request");

    /// <summary>SND-WAKE-004: the caller's `expectSeat` is old.</summary>
    public static readonly ErrorDefinition WakeSeatChanged = new("SND-WAKE-004", ErrorKind.Conflict, "The card's seat changed since you looked");

    /// <summary>SND-WAKE-005: the request id was used for another request.</summary>
    public static readonly ErrorDefinition WakeRequestIdReused = new("SND-WAKE-005", ErrorKind.Conflict, "That request id was used for another request");

    /// <summary>SND-WAKE-006: the card's queue is full.</summary>
    public static readonly ErrorDefinition WakeQueueFull = new("SND-WAKE-006", ErrorKind.Conflict, "The queue of the card is full");

    /// <summary>SND-WAKE-007: an agent session asks for a card that is not its own.</summary>
    public static readonly ErrorDefinition WakeNotYourCard = new("SND-WAKE-007", ErrorKind.Forbidden, "An agent session may only wake its own card's agent");

    /// <summary>SND-WAKE-008: an earlier message to this card is uncertain.</summary>
    public static readonly ErrorDefinition WakeUncertainEarlier = new("SND-WAKE-008", ErrorKind.Conflict, "An earlier message to this card is uncertain");

    /// <summary>SND-WAKE-009: the agent is not installed or not signed in.</summary>
    public static readonly ErrorDefinition WakeAgentUnavailable = new("SND-WAKE-009", ErrorKind.Conflict, "That agent is not installed or not signed in");

    /// <summary>SND-WAKE-010: the agent is out of usage.</summary>
    public static readonly ErrorDefinition WakeOutOfUsage = new("SND-WAKE-010", ErrorKind.Conflict, "That agent is out of usage");

    /// <summary>SND-WAKE-011: three different tries on this card failed.</summary>
    public static readonly ErrorDefinition WakeTriesUsed = new("SND-WAKE-011", ErrorKind.Conflict, "Three different tries on this card failed");

    /// <summary>SND-WAKE-012: only the owner or the paired phone may do that.</summary>
    public static readonly ErrorDefinition WakeOwnerOnly = new("SND-WAKE-012", ErrorKind.Forbidden, "Only the owner or the paired phone may do that");

    /// <summary>SND-WAKE-013: the message to take back is delivered already, or uncertain.</summary>
    public static readonly ErrorDefinition WakeAlreadySent = new("SND-WAKE-013", ErrorKind.Conflict, "That message is sent already");

    /// <summary>SND-WAKE-014: no message with that request id.</summary>
    public static readonly ErrorDefinition WakeUnknownMessage = new("SND-WAKE-014", ErrorKind.NotFound, "No message with that request id");

    /// <summary>SND-WAKE-015: the model doesn't offer that effort.</summary>
    public static readonly ErrorDefinition WakeEffortUnknown = new("SND-WAKE-015", ErrorKind.Conflict, "The model doesn't offer that effort");

    /// <summary>SND-WAKE-016: an attachment is unknown or belongs to another card.</summary>
    public static readonly ErrorDefinition WakeAttachmentUnknown = new("SND-WAKE-016", ErrorKind.NotFound, "That attachment is unknown or belongs to another card");

    /// <summary>SND-WAKE-017: neither the card, its board nor the request names a repo of this computer, so no first agent can start.</summary>
    public static readonly ErrorDefinition WakeNoRepo = new("SND-WAKE-017", ErrorKind.Conflict, "No repo of this computer is named for the card's agent");

    /// <summary>SND-WAKE-018: the skill a column sends is not installed for the card's agent, or that agent runs no skills.</summary>
    public static readonly ErrorDefinition WakeSkillMissing = new("SND-WAKE-018", ErrorKind.Conflict, "That skill is not installed for the card's agent");

    /// <summary>SND-WAKE-019: the card has no such value for the column's skill, or its form is wrong.</summary>
    public static readonly ErrorDefinition WakeSkillValue = new("SND-WAKE-019", ErrorKind.Conflict, "The card has no usable value for the skill");

    /// <summary>SND-WAKE-020: the card's agent can't be switched now: it works, asks, or something of it still runs (issue 5696).</summary>
    public static readonly ErrorDefinition WakeAgentBusy = new("SND-WAKE-020", ErrorKind.Conflict, "The card's agent is busy");

    /// <summary>SND-WAKE-021: the text stands in the agent's input box and Enter was not pressed, because nothing tells the box from a question (issue 7127; fix: press Enter in its terminal).</summary>
    public static readonly ErrorDefinition WakeNotEntered = new("SND-WAKE-021", ErrorKind.Conflict, "The text stands in the agent's input box and was not sent");

    /// <summary>SND-WAKE-099: the contract is on main and the engine is not; the last part of issue 6030 removes this code.</summary>
    public static readonly ErrorDefinition WakeNotBuilt = new("SND-WAKE-099", ErrorKind.Unavailable, "Waking a card's agent is not built yet; nothing was sent or started");

    private static ErrorDefinition[] EveryWake() =>
    [
        WakeAgentUnreachable, WakeNoCardForPull, WakeManyCardsForPull, WakeSeatChanged, WakeRequestIdReused, WakeQueueFull, WakeNotYourCard, WakeUncertainEarlier,
        WakeAgentUnavailable, WakeOutOfUsage, WakeTriesUsed, WakeOwnerOnly, WakeAlreadySent, WakeUnknownMessage, WakeEffortUnknown, WakeAttachmentUnknown, WakeNoRepo, WakeSkillMissing, WakeSkillValue, WakeAgentBusy, WakeNotEntered, WakeNotBuilt,
    ];
}
