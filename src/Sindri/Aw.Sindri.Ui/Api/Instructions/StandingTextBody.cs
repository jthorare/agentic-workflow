namespace Aw.Sindri.Ui.Api.Instructions;

/// <summary>The body of POST /sindri/instructions.</summary>
/// <param name="Text">The new text; empty takes it away.</param>
/// <param name="Board">The board whose text it is, or null for the text every agent gets.</param>
internal sealed record StandingTextBody(string Text, string? Board = null);
