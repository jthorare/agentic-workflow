using System.ComponentModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the frame needs of a tab's (or a sheet's) view model.</summary>
internal interface IPhoneTab : INotifyPropertyChanged
{
    /// <summary>Gets what reads again. It runs when the tab comes up with the link up.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>
    /// The page came onto the screen or left it. On means: it is the page a person sees, the link is up and the app is in front. It is called only on a change.
    /// What streams starts and stops here; a page that was taken off for good is disposed afterwards, when it is <see cref="IDisposable"/>.
    /// </summary>
    /// <param name="on">Whether it is seen and live.</param>
    public void Shown(bool on)
    {
    }

    /// <summary>
    /// Says, before each <see cref="Shown"/> and at each change, whether what was last drawn stays: true while this is the page a person looks at
    /// and the link is being made again. A page that turns off then still ends what streams, and keeps only the picture.
    /// </summary>
    /// <param name="picture">Whether the picture stays.</param>
    public void Keep(bool picture)
    {
    }

    /// <summary>Gets a value indicating whether it reads again when a page over the tabs is taken off it, though no event asked for that.</summary>
    public bool ReadsOnReturn => false;

    /// <summary>The link went, or the app left: what was read may be old until the next read.</summary>
    public void LinkLost()
    {
    }

    /// <summary>The link is no longer being made again: a page says nothing that promises a read soon.</summary>
    public void LinkGaveUp()
    {
    }

    /// <summary>Gets the buttons that stand on the row of the page's name, or null. Raise a change of 'Tools' when they change.</summary>
    public object? Tools => null;

    /// <summary>Gets the mark on the tab, or null. Raise a change of 'Badge' when it moves.</summary>
    public string? Badge => null;

    /// <summary>Gets why the last read or call failed, or null.</summary>
    public string? Problem => null;

    /// <summary>Gets how far into Sindri's history the last read reaches, for the one tab that the live reads follow. Null on every other.</summary>
    public long? Head => null;

    /// <summary>Gets a value indicating whether the person typed something here that is not sent and goes when another computer takes over.</summary>
    public bool HoldsText => false;
}
