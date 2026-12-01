using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.MarkHomeRowDone;

/// <summary>
/// Marks a Home row done, or takes that back (POST /sindri/home/rows/{id}/done and /undo, 'sindri home done|undo'; home spec §5.4, §8): Sindri's own state, never a source write.
/// The catalog variant is the direction. The owner's only: a launched session is refused (SND-AUTH-002).
/// </summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The row version the owner read; a different current version is SND-HOME-003 and nothing is written.</param>
/// <param name="HeadSha">The PR head the owner saw, kept with a Done on a PR row so a new head brings the row back; null for any other row and for Undo.</param>
/// <param name="Undo">True to revive the row this owner marked done in the last 5 s (SND-HOME-009 after that).</param>
public sealed record MarkHomeRowDoneRequest(HomeRowId Id, long Version, string? HeadSha, bool Undo) : ICommand<MarkHomeRowDoneResponse>, IClassifiedCommand
{
    /// <inheritdoc/>
    public string Variant => Undo ? "undo" : "done";

    /// <inheritdoc/>
    public bool CarriesProtectedFields => false;
}
