using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>A port over one seeded <see cref="BoardWakeCase"/>.</summary>
/// <param name="Port">The port.</param>
/// <param name="Ask">The red pull request.</param>
/// <param name="Card">The seeded card, or null when no card holds the pull request.</param>
public sealed record BoardWakeFixture(IBoardWakePort Port, BoardWakeAsk Ask, BoardCardId? Card);
