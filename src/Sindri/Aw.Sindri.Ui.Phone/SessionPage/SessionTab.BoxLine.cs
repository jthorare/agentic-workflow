using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <content>The one line above the box.</content>
internal sealed partial class SessionTab
{
    /// <inheritdoc />
    public string? BoxLine
    {
        get
        {
            if (_wasOn && !_on)
            {
                return _readAt is { } at
                    ? SessionWords.AwaySince(PhoneTime.Of(_clock).Past(at))
                    : SessionWords.Away;
            }

            var (fate, why) = (Fate(), WhyNoBox());
            if (fate is null || why is null)
            {
                return fate ?? why;
            }

            return $"{fate} · {why}";
        }
    }

    /// <inheritdoc />
    public bool BoxLineWarns => (_wasOn && !_on) || Chat.Failed > 0 || Chat.Unsure > 0 || Chat.IsRefused;

    private string? WhyNoBox()
    {
        if (Ended)
        {
            return SessionWords.HasEnded;
        }

        return SourceTakes ? null : SessionWords.ReadOnly;
    }

    private string? Fate()
    {
        if (Chat.Failed > 0)
        {
            return SessionWords.Failed(Chat.Failed);
        }

        // why: before the refusal of the last try, which says nothing of the one before it
        if (Chat.Unsure > 0)
        {
            return SessionWords.Unsure(Chat.Unsure);
        }

        if (Chat.IsRefused)
        {
            return SessionWords.Failed(1);
        }

        var waits = Chat.Queued > 0 ? SessionWords.Waits(Chat.Queued) : null;
        if (!Chat.IsWorking)
        {
            return waits;
        }

        return waits is null ? SessionWords.Working : $"{SessionWords.Working} {waits}";
    }
}
