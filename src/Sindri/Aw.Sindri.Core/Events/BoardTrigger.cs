namespace Aw.Sindri.Core.Events;

/// <summary>Event names shared by board bindings and stage reservations.</summary>
public static class BoardTrigger
{
    /// <summary>Triggers when a card enters the bound column.</summary>
    public const string EventEnter = "enter";

    /// <summary>Triggers when a card exits the bound column.</summary>
    public const string EventExit = "exit";

    /// <summary>Triggers on an explicit owner/board action while the card sits in the bound column.</summary>
    public const string EventAction = "action";
}
