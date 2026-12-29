using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>The last agent of a card with none running.</summary>
/// <param name="Seen">The launch a person's message is aimed at.</param>
/// <param name="Gone">The ended launch whose conversation can go on; null when the agent is not proven gone.</param>
internal sealed record CardConversation(string Seen, LaunchRow? Gone)
{
    /// <summary>Whether the agent ended as idle in a run that hasn't closed yet: a message waits and goes in once the conversation is back.</summary>
    public bool Closing { get; init; }

    /// <summary>The agent provider of <see cref="Seen"/>, or null when unknown.</summary>
    public string? Provider { get; init; }
}
