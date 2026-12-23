using System.ComponentModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the frame needs of a tab's (or a sheet's) view model.</summary>
internal interface IPhoneTab : INotifyPropertyChanged
{
    /// <summary>Gets what reads again. It runs when the tab comes up with the link up.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets the mark on the tab, or null. Raise a change of 'Badge' when it moves.</summary>
    public string? Badge => null;

    /// <summary>Gets how far into Sindri's history the last read reaches, for the one tab that the live reads follow. Null on every other.</summary>
    public long? Head => null;
}
