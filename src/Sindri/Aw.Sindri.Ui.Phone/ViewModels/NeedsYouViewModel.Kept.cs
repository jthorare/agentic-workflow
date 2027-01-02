using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Snapshots;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What the phone kept of an earlier read: its words, to look at until Sindri is read again.</content>
internal sealed partial class NeedsYouViewModel
{
    /// <summary>Gets from when the cards are while they are the ones that this phone kept, else null.</summary>
    public string? Kept { get; private set => Set(ref field, value); }

    private void ShowKept()
    {
        if (_snapshots.Read<NeedsYouSnapshot>() is { Rows.Count: > 0 } kept)
        {
            _list.Follow([.. kept.Rows.Select(static r => new NeedsYouCard(r.Title, r.Reason, r.Question, [])
            {
                Id = r.Id,
                Key = "kept\n" + r.Id,
                IsKept = true,
            })]);
            Panes.Update();
            Kept = PhoneLabels.Kept(PhoneTime.Of(_clock).Past(kept.At));
        }
    }

    private void Keep(IReadOnlyList<NeedsYouRowView> rows, Dictionary<string, NeedsYouDecisionView> listed, int turn) => _snapshots.Keep(
        new NeedsYouSnapshot(_clock.GetUtcNow(), [.. rows.Select(row => new KeptRow(row.Id, row.Title, row.Reason, Joined(row, listed)?.Question))]), turn);

    private static NeedsYouDecisionView? Joined(NeedsYouRowView row, Dictionary<string, NeedsYouDecisionView> listed) =>
        row.Decision ?? (row.Subject is { } subject ? listed.GetValueOrDefault(subject.Id) : null);
}
