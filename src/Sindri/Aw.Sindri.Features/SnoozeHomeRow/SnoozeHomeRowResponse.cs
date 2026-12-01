using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.SnoozeHomeRow;

/// <summary>The row after the write: its new version, state and wake time, as the Home view will hold it once the projector folds the event.</summary>
/// <param name="Row">The row.</param>
public sealed record SnoozeHomeRowResponse(HomeRow Row);
