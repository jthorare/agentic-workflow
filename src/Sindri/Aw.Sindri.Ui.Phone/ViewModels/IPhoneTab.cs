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
    /// Says, before each <see cref="Shown"/> and at each change, whether the link is up and the app is in front, also while another page shows. A page that
    /// was left a moment ago may stay connected only while this is true.
    /// </summary>
    /// <param name="on">Whether the computer can be reached from the screen.</param>
    public void Reachable(bool on)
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

    /// <summary>Gets the command that presents the start form on the Wall tab.</summary>
    public PhoneCommand? StartAgent => null;

    /// <summary>Gets the buttons that stand on the row of the page's name, or null. Raise a change of 'Tools' when they change.</summary>
    public object? Tools => null;

    /// <summary>Gets the mark on the tab, or null. Raise a change of 'Badge' when it moves.</summary>
    public string? Badge => null;

    /// <summary>Gets why the last read or call failed, or null.</summary>
    public string? Problem => null;

    /// <summary>Tells whether an event can change what this page shows. A type it doesn't know can.</summary>
    /// <param name="type">The event's type.</param>
    /// <returns>False when the page needn't be read again for it.</returns>
    public bool Follows(string type) => EventReach.Any(type);

    /// <summary>
    /// Gets how long a read stays good while no event changes it: coming back to the tab within that time reads nothing. Zero reads each time.
    /// </summary>
    public TimeSpan GoodFor => TimeSpan.Zero;

    /// <summary>Gets how far into Sindri's history the last read reaches, for the one tab that the live reads follow. Null on every other.</summary>
    public long? Head => null;
}
