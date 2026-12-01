using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.MarkHomeRowDone;

/// <summary>The row after the write: its new version and state, as the Home view will hold it once the projector folds the event.</summary>
/// <param name="Row">The row.</param>
public sealed record MarkHomeRowDoneResponse(HomeRow Row);
