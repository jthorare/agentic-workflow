using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What stands under a link that didn't open on the phone, on a card and in a chat.</summary>
internal sealed class LinkNote : ObservableObject
{
    private bool _unseen;
    private static int _externalOpenTaps;

    internal static int ExternalOpenTaps => Volatile.Read(ref _externalOpenTaps);

    /// <summary>Gets why it didn't open and its address, or null.</summary>
    public string? Unopened
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets the words on the button that copies the address.</summary>
    public string CopyLabel
    {
        get;
        private set => Set(ref field, value);
    } = CardLabels.CopyLink;

    /// <summary>Gets the address that didn't open, or null.</summary>
    internal Uri? Address { get; private set; }

    /// <summary>A link was tapped. An address of the computer is not handed to the phone.</summary>
    /// <param name="address">The page or the file.</param>
    /// <param name="open">Hands a page to the phone; says whether it opened.</param>
    /// <returns>The task.</returns>
    internal async Task Open(Uri address, Func<Uri, CancellationToken, Task<bool>> open)
    {
        // why: forgetting first lets the same words be said again
        Forget();
        if (CardLink.IsOnComputer(address))
        {
            Say(address, CardLabels.OnlyOnComputer, address.AbsoluteUri);
        }
        else
        {
            _ = Interlocked.Increment(ref _externalOpenTaps);
            if (!await open(address, CancellationToken.None).ConfigureAwait(true))
            {
                Say(address, CardLabels.LinkFailed, CardLink.Plain(address));
            }
        }
    }

    /// <summary>The address was copied.</summary>
    internal void Copied() => CopyLabel = PhoneLabels.Copied;

    /// <summary>True once for each new note: a message that is scrolled back to must not pull the page to its note.</summary>
    /// <returns>Whether no view has gone to this note yet.</returns>
    internal bool TakeUnseen()
    {
        var unseen = _unseen;
        _unseen = false;
        return unseen;
    }

    /// <summary>Says nothing of an old tap.</summary>
    internal void Forget() => (Address, Unopened) = (null, null);

    private void Say(Uri address, string why, string shown)
    {
        Address = address;
        CopyLabel = CardLabels.CopyLink;
        _unseen = true;
        Unopened = $"{why} {shown}";
    }
}
