using System.Globalization;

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
                    ? SessionWords.AwaySince(TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture))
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
        if (Chat.Failed > 0 || Chat.IsRefused)
        {
            return SessionWords.Failed(Math.Max(1, Chat.Failed));
        }

        if (Chat.Unsure > 0)
        {
            return SessionWords.Unsure(Chat.Unsure);
        }

        var waits = Chat.Queued > 0 ? SessionWords.Waits(Chat.Queued) : null;
        if (!Chat.IsWorking)
        {
            return waits;
        }

        return waits is null ? SessionWords.Working : $"{SessionWords.Working} {waits}";
    }
}
