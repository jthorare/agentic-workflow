using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>An ended conversation of a card that can go on: the launch that began it, and the newest one of it.</summary>
/// <param name="Origin">The launch whose worktree holds the conversation.</param>
/// <param name="Last">The newest ended launch of it.</param>
internal sealed record CardConversation(LaunchRow Origin, LaunchRow Last);
