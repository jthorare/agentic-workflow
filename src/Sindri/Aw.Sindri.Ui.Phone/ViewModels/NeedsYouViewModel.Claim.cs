namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What the tab may say about how old its list is, and that nothing waits.</content>
internal sealed partial class NeedsYouViewModel
{
    private bool _on;
    private int _losses;
    private int _readAfter = -1;   // the losses of the link that had happened when the last good read began
    private DateTimeOffset? _lastRead;

    /// <summary>Gets a value indicating whether the tab is on, Sindri was read since the link was last lost, the last read worked, and nothing waits.</summary>
    public bool IsEmpty => !IsLoading && Problem is null && _on && _readAfter == _losses && Cards.Count == 0;

    /// <summary>Gets the line that says from when the list is, after a lost link or a failed read; else null.</summary>
    // why: a read that a loss cut still shows what was there before it
    public string? Old => (_readAfter != _losses || Problem is not null) && _lastRead is { } at ? CardLabels.LastRead(_clock, at) : null;

    /// <summary>Gets the words of a page that has nothing to show yet.</summary>
    public string LoadingLine { get; private set => Set(ref field, value); } = PhoneLabels.LoadingPage;

    void IPhoneTab.LinkGaveUp() => LoadingLine = PhoneLabels.WaitingForLink;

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
