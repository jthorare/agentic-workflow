using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Where the work of what a board shows is.</summary>
/// <param name="Card">The card's id; an id that is no stored card adds nothing.</param>
/// <param name="Pr">The pull request it shows, or null.</param>
/// <param name="Sessions">The session refs it shows.</param>
internal sealed record GetWorkplaceRequest(string? Card, string? Pr, IReadOnlyList<string> Sessions) : IQuery<GetWorkplaceResponse>;
