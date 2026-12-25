using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Instructions;

/// <summary>Reads the owner's standing instructions (GET /sindri/instructions, 'sindri instructions show').</summary>
/// <param name="Board">A board whose text is read too, or null.</param>
internal sealed record GetStandingInstructionsRequest(string? Board) : IQuery<GetStandingInstructionsResponse>;
