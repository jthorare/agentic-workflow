using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Instructions;

/// <summary>Replaces one of the owner's standing instructions (POST /sindri/instructions, 'sindri instructions set'). The owner's only (at this computer or on a paired device).</summary>
/// <param name="Text">The new text; empty takes it away.</param>
/// <param name="Board">The board whose text it is, or null for the text every agent gets.</param>
/// <param name="ExpectedSha256">Optional lowercase hex SHA-256 of the previously read text; returns 409 (SND-INST-409) if the stored text changed.</param>
internal sealed record SetStandingInstructionsRequest(
    string Text,
    string? Board = null,
    string? ExpectedSha256 = null) : ICommand<SetStandingInstructionsResponse>;
