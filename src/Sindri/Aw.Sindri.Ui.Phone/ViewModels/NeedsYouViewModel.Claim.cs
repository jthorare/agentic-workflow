namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What the tab may say when it lists nothing.</content>
internal sealed partial class NeedsYouViewModel
{
    private bool _on;
    private int _losses;
    private int _readAfter = -1;   // the losses of the link that had happened when the last good read began
    private DateTimeOffset? _lastRead;

    /// <summary>Gets a value indicating whether the tab is on, Sindri was read since the link was last lost, the last read worked, and nothing waits.</summary>
    public bool IsEmpty => !IsLoading && Problem is null && _on && _readAfter == _losses && Cards.Count == 0;

    /// <summary>Gets when Sindri was last read, while nothing is listed and that read may be old; else null.</summary>
    public string? Old => !IsLoading && !IsEmpty && Cards.Count == 0 && _lastRead is { } at
        ? CardLabels.LastRead(new PhoneTime(_clock.GetUtcNow(), _clock.LocalTimeZone, TwentyFour: true).Past(at))
        : null;

    /// <inheritdoc />
    void IPhoneTab.LinkLost()
    {
        _losses++;
        Claim();
    }

    private void Claim()
    {
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(Old));
    }
}
