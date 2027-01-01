using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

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

    /// <summary>The launch whose worktree and branch the agent of <see cref="After"/> worked in: an earlier one when that agent took over from it (issue 5696).</summary>
    public LaunchId? Worked { get; init; }

    /// <summary>The card's sessions that ended as idle: an idle end stops nothing, so each is stopped before this agent starts.</summary>
    public IReadOnlyList<LaunchRow> Idle { get; init; } = [];

    /// <summary>The provider of <see cref="Launch"/> when <see cref="Asked"/> is true, or null.</summary>
    public string? Provider { get; init; }

    /// <summary>The provider of <see cref="After"/>, or null.</summary>
    public string? AfterProvider { get; init; }
}
