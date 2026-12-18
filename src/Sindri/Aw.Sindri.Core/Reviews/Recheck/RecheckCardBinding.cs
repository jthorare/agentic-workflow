using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>The board card a read was started for, at the version it saw. A changed version or hands-off stops the record.</summary>
/// <param name="Card">The card.</param>
/// <param name="Version">The card's version when the read started.</param>
public sealed record RecheckCardBinding(BoardCardId Card, long Version);
