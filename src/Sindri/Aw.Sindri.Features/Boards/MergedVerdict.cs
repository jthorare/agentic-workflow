using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the pull requests of the cards say this tick.</summary>
/// <param name="Done">Cards that go to Done for a merged pull request.</param>
/// <param name="Held">Cards that stay, whatever their issue says.</param>
/// <param name="Failed">The first card whose pull request couldn't be read, or null.</param>
internal sealed record MergedVerdict(IReadOnlySet<BoardCardId> Done, IReadOnlySet<BoardCardId> Held, Error? Failed);
