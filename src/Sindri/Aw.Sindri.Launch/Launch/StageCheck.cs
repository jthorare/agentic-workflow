using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Asks whether the card stage a launch was bound to still holds. The run store answers it, so the launcher names no database.</summary>
/// <param name="request">The launch.</param>
/// <param name="dispatch">True right before the session starts, when the check also takes the card's one seat.</param>
/// <param name="cancellationToken">Cancels the check.</param>
/// <returns>Success, or the refusal.</returns>
internal delegate ValueTask<Result<Unit>> StageCheck(LaunchRequest request, bool dispatch, CancellationToken cancellationToken);
