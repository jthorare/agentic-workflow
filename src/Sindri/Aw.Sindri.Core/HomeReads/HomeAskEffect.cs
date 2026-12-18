namespace Aw.Sindri.Core.HomeReads;

/// <summary>What one action on a decision would do (issue 5251), said before it is sent and again in the answer to the act.</summary>
/// <param name="Action">'accept', 'choose', 'clarify' or 'defer'.</param>
/// <param name="Option">The option it sends, or null when the action takes a text or a time.</param>
/// <param name="Effect">The effect, naming the exact target.</param>
public sealed record HomeAskEffect(string Action, string? Option, string Effect);
