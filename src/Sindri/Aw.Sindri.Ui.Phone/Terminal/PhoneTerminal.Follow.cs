using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <content>The session goes on under another id.</content>
internal sealed partial class PhoneTerminal
{
    private bool _over;   // the stream ended: nothing dials by itself any more

    /// <inheritdoc />
    public void Retarget(WallTarget target)
    {
        if (_closed.IsCancellationRequested)
        {
            return;
        }

        _target = target;
        if (_over)
        {
            Redial();
        }
    }

    // why: the session may have changed its id while the old one was dialled; that end says nothing about it
    private void Over(LiveEnd end, WallTarget asked)
    {
        if (!ReferenceEquals(asked, _target) && !_closed.IsCancellationRequested)
        {
            Redial();
            return;
        }

        Ended(end.Words(), retry: end != LiveEnd.AccessEnded);
    }
}
