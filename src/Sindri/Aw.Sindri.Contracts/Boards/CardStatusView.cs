namespace Aw.Sindri.Contracts.Boards;

/// <summary>A card's status line as the server made it; a screen draws it and works nothing out itself.</summary>
/// <param name="Word">What the chip says.</param>
/// <param name="Tone">The colour: 'quiet', 'active', 'waiting', 'failed' or 'ok'.</param>
/// <param name="Line">The one small line.</param>
/// <param name="Since">When this state began; the screen counts the minutes from it. Null when nothing says so.</param>
/// <param name="NeedsYou">True only when a person must act.</param>
/// <param name="Stage">The stage, or null.</param>
/// <param name="Step">The step inside the stage, or null.</param>
/// <param name="Steps">How many steps the stage has, or null.</param>
public sealed record CardStatusView(
    string Word,
    string Tone,
    string Line,
    DateTimeOffset? Since = null,
    bool NeedsYou = false,
    string? Stage = null,
    int? Step = null,
    int? Steps = null);
