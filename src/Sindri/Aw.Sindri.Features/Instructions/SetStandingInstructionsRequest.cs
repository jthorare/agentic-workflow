using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Instructions;

/// <summary>Replaces one of the owner's standing instructions (POST /sindri/instructions, 'sindri instructions set'). The owner's only.</summary>
/// <param name="Text">The new text; empty takes it away.</param>
/// <param name="Board">The board whose text it is, or null for the text every agent gets.</param>
/// <param name="BaseVersion">The version of the text this one was made from, or null to replace whatever is there.</param>
internal sealed record SetStandingInstructionsRequest(string Text, string? Board = null, string? BaseVersion = null) : ICommand<SetStandingInstructionsResponse>;
