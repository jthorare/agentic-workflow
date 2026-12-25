namespace Aw.Context.Core.Linear;

/// <summary>A stored issue that has a parent, as the board's count reads it.</summary>
/// <param name="Parent">The parent's identifier, 'ENG-3'.</param>
/// <param name="Identifier">The issue's own identifier.</param>
/// <param name="Title">Its title, scrubbed; the identifier when the scrubber withheld it.</param>
/// <param name="StateType">The state's type, 'completed' or 'canceled' among them; null when unknown.</param>
/// <param name="StateRaw">Linear's own word for the state.</param>
public sealed record LinearSubtask(string Parent, string Identifier, string Title, string? StateType, string? StateRaw);
