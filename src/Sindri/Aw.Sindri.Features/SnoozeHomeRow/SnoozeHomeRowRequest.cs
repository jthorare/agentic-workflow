using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.SnoozeHomeRow;

/// <summary>
/// Snoozes a Home row (POST /sindri/home/rows/{id}/snooze, 'sindri home snooze'; home spec §5.3, §8): Sindri's own state, never a source write.
/// Exactly one of <see cref="Until"/> and <see cref="Preset"/> is set. The owner's only: a launched session is refused (SND-AUTH-002).
/// </summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The row version the owner read; a different current version is SND-HOME-003 and nothing is written.</param>
/// <param name="Until">Typed time such as <c>fri 14:00</c>, <c>nov 20</c> or <c>in 2h</c> (SND-HOME-007 when unreadable, SND-HOME-008 when past or over 365 days away); null when a preset is named.</param>
/// <param name="Preset">A preset key: <c>later-today</c>, <c>tomorrow</c>, <c>monday</c> or <c>next-week</c>; null when a time is typed.</param>
/// <param name="UnlessReplied">True to wake the row early when addressed activity arrives.</param>
public sealed record SnoozeHomeRowRequest(HomeRowId Id, long Version, string? Until, string? Preset, bool UnlessReplied) : ICommand<SnoozeHomeRowResponse>, IClassifiedCommand
{
    /// <inheritdoc/>
    public string Variant => "snooze";

    /// <inheritdoc/>
    public bool CarriesProtectedFields => false;
}
