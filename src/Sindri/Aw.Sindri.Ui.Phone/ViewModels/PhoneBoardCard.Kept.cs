namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>Whether the card is one that this phone kept, which can only be looked at.</content>
internal sealed partial class PhoneBoardCard
{
    /// <summary>Gets a value indicating whether Sindri said all this in this run of the app, so that it can be changed. False for a card that this phone kept.</summary>
    public bool IsConfirmed { get; private set => Set(ref field, value); } = true;

    /// <summary>The board on the screen is one that this phone kept, or was read.</summary>
    /// <param name="kept">Whether it was kept.</param>
    internal void ShowKept(bool kept)
    {
        if (IsConfirmed != kept)
        {
            return;   // why: this is said after every read, and nearly always the same
        }

        IsConfirmed = !kept;
        Talk?.IsHeld = kept;
    }
}
