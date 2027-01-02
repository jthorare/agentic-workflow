using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>A tapped notification: its question is picked, and a reply that didn't go through is back in the box.</content>
internal sealed partial class NeedsYouViewModel
{
    private PhoneNote? _arrived;

    /// <summary>Gets a value indicating whether an answer is typed and not sent.</summary>
    internal bool HoldsText => Cards.Any(static c => !string.IsNullOrWhiteSpace(c.Reply));

    /// <summary>The next read picks what the notification is about.</summary>
    /// <param name="note">The notification.</param>
    internal void Arrive(PhoneNote note) => _arrived = note;

    private async Task Settle(IReadOnlyList<NeedsYouRowView> rows, int generation)
    {
        if (_arrived is not { } note)
        {
            return;
        }

        NeedsYouRowView? row = null;
        if (note.Target is { } target)
        {
            var found = await CardQuestion.Find(_api, _address(), target, rows, CancellationToken.None).ConfigureAwait(true);
            if (generation != _generation || _arrived != note)
            {
                return;   // why: a later read, or a later tap, settles it
            }

            row = found.IsSuccess ? found.Value : null;
        }

        _arrived = null;
        if (row is not null)
        {
            Panes.Seek(row.Id);
        }

        if (note.Reply is { } reply && !TakesBack(row, reply, note.At))
        {
            Refused.Text = PhoneLabels.ReplyHasNoPlace(reply);
        }
    }

    // why: a question asked after the notification is another one, so the text waits there until the person edits it
    private bool TakesBack(NeedsYouRowView? row, string reply, DateTimeOffset at)
    {
        if (row is null || _questions.GetValueOrDefault(row.Id) is not { TakesReply: true } card
            || (!string.IsNullOrWhiteSpace(card.Reply) && !string.Equals(card.Reply, reply, StringComparison.Ordinal)))
        {
            return false;
        }

        card.Reply = reply;
        if (row.Since > at)
        {
            card.Draft.Flag(changed: true);
        }

        return true;
    }
}
