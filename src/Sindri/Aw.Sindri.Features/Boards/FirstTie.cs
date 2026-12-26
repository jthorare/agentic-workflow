using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>How a kept message hangs on a card's own agent.</summary>
/// <param name="Launch">The launch: the last one whose first message holds it, else the one it was written for.</param>
/// <param name="Carried">True when that launch got it with its first message.</param>
/// <param name="Unstarted">True when that launch failed or was never asked for, so the message reached nobody.</param>
/// <param name="Started">True when that launch started an agent.</param>
internal sealed record FirstTie(LaunchId Launch, bool Carried, bool Unstarted, bool Started);
