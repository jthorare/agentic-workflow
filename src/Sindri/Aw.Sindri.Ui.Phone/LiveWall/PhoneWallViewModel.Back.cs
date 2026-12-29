using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// The wall that comes back: what ended meanwhile gives up its pane at the first read, and is named once.
internal sealed partial class PhoneWallViewModel
{
    private int? _returned;   // how many reads had been asked when the wall came back; null once a later one has answered
    private int _out;   // the reads that have not answered

    /// <summary>Gets the line that names the sessions that ended while the wall was away; empty otherwise.</summary>
    public string Gone { get; private set => Set(ref field, value); } = string.Empty;

    // why: a chat and the start form write no ledger event
    bool IPhoneTab.ReadsOnReturn => true;

    private async Task<Result<SessionList>> Ask(CancellationToken cancellationToken)
    {
        _out++;
        try
        {
            return await _list(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _out--;
        }
    }

    // why: nobody watched the terminals of the old list end, so no last screen of theirs is owed a place. From then on one that ends stays where it is
    private List<SessionRowView> Heard(int asked, IReadOnlyList<SessionRowView> read)
    {
        if (!_shown || _returned is not { } before || asked <= before)
        {
            return KeepingEnded(read);
        }

        _returned = null;
        Gone = string.Join('\n', _sessions
            .Where(s => _terminals.Exists(t => string.Equals(t.Ref, s.Ref, StringComparison.Ordinal)) && !read.Any(r => string.Equals(r.Ref, s.Ref, StringComparison.Ordinal)))
            .Select(static s => NameOf(s) + " " + Ended));
        return [.. read];
    }
}
