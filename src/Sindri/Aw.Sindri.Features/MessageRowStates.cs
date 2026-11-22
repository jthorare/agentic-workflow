using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features;

/// <summary>
/// Marks list rows Done or snoozed from Home's view (messages spec §7.1 item 4, W9): Done and snooze are Home's per-row state (decision 13), keyed by the
/// row's id, which is the Messages row key. A row Home holds no state for, or a view that can't be read, stays open: the list never hides a thread it
/// can't classify. It sits outside a slice because the Needs reply list (ListMessageRows) reads it, and one slice never references another.
/// </summary>
/// <param name="view">Home's rows.</param>
internal sealed class MessageRowStates(IHomeViewReader view)
{
    /// <summary>The rows with <see cref="ThreadRow.Done"/> and <see cref="ThreadRow.Snoozed"/> set from Home's state.</summary>
    /// <param name="rows">The rows, in order.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows, in the same order.</returns>
    public async ValueTask<IReadOnlyList<ThreadRow>> Mark(IReadOnlyList<ThreadRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var marked = new List<ThreadRow>(rows.Count);
        foreach (var row in rows)
        {
            var state = HomeRowId.TryFrom(row.Key, out var id) ? await view.Get(id, cancellationToken).ConfigureAwait(false) : null;
            marked.Add(state is { IsSuccess: true, Value: { } home }
                ? row with { Done = home.State == HomeState.Done, Snoozed = home.State == HomeState.Snoozed }
                : row);
        }

        return marked;
    }
}
