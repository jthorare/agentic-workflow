using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>The last agent of a card with none running.</summary>
/// <param name="Seen">The launch, or the linked session Sindri does not know: what a person's message is aimed at.</param>
/// <param name="Gone">The ended launch whose conversation can go on; null when the agent is not proven gone.</param>
internal sealed record CardConversation(string Seen, LaunchRow? Gone);
