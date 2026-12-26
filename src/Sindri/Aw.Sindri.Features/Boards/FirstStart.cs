using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>The agent a card gets (issue 6086).</summary>
/// <param name="Launch">Its launch.</param>
/// <param name="Asked">True when the launch was asked for already.</param>
/// <param name="Tried">The work items of earlier tries.</param>
/// <param name="After">The ended agent whose conversation this one can't continue, or null.</param>
internal sealed record FirstStart(LaunchId Launch, bool Asked, IReadOnlyList<ItemId> Tried, LaunchId? After)
{
    /// <summary>The ids of this launch and of the ones before it.</summary>
    public IReadOnlyList<LaunchId> Ids { get; init; } = [];
}
