namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>
/// The status line of a card (seam A of the work team), made by the server so every screen says the same. It is a shape only for now: W6 fills it, and until then every card's status is
/// null and left out of the JSON.
/// </summary>
/// <param name="Word">What the chip says.</param>
/// <param name="Tone">The colour.</param>
/// <param name="Line">The one small line, 90 characters at most. It may hold text from outside, so a fenced answer fences it like a title.</param>
/// <param name="Since">When an agent began to work or ask, or the run ended; the screen counts the minutes from it. Null when nothing says so; it is written all the same, because the terminal reads every field back.</param>
/// <param name="NeedsYou">True only when a person must act.</param>
/// <param name="Stage">The stage of the workflow the card is in, or null.</param>
/// <param name="Step">The step inside the stage, or null.</param>
/// <param name="Steps">How many steps the stage has, or null.</param>
public sealed record CardStatus(
    CardStatusWord Word,
    CardStatusTone Tone,
    string Line,
    DateTimeOffset? Since,
    bool NeedsYou,
    string? Stage = null,
    int? Step = null,
    int? Steps = null);
