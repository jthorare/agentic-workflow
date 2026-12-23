using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A tab or a sheet of one computer: its view model, and how its view is made.</summary>
/// <param name="label">Its title.</param>
/// <param name="model">Its view model.</param>
/// <param name="view">Makes its view.</param>
internal sealed class PhonePage(string label, IPhoneTab model, Func<object> view) : ObservableObject
{
    /// <summary>Gets the title.</summary>
    public string Label { get; } = label;

    /// <summary>Gets the view model.</summary>
    public IPhoneTab Model { get; } = model;

    /// <summary>Gets what makes the view.</summary>
    public Func<object> View { get; } = view;

    /// <summary>Gets or sets a value indicating whether it is the one on the screen.</summary>
    public bool IsShown
    {
        get;
        set => Set(ref field, value);
    }
}
