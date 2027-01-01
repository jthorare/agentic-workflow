using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A tab or a sheet of one computer: its view model, and how its view is made.</summary>
/// <param name="label">Its title.</param>
/// <param name="model">Its view model.</param>
/// <param name="view">Makes its view.</param>
internal sealed class PhonePage(string label, IPhoneTab model, Func<object> view) : ObservableObject
{
    internal PhoneTabId Id { get; init; }

    /// <summary>Gets or sets what takes a notification to this page; it returns a line to show, or null.</summary>
    internal Func<PhoneNote, string?>? Arrive { get; set; }

    internal bool IsSecondary => Id is PhoneTabId.Wall or PhoneTabId.Usage;

    /// <summary>Gets the title.</summary>
    public string Label { get; } = label;

    /// <summary>Gets a value indicating whether the page over the tabs is closed with a cross, as a form is, and not left with "Back".</summary>
    public bool Closes { get; init; }

    /// <summary>Gets what a screen reader calls the button that takes the page off.</summary>
    public string Leave => Closes ? "Close" : "Back";

    /// <summary>Gets the tab bar's drawing.</summary>
    public string Icon { get; init; } = PhoneIcons.Other;

    /// <summary>Gets the view model.</summary>
    public IPhoneTab Model { get; } = model;

    /// <summary>Gets what makes the view that stands beside the computer while this shows, or null.</summary>
    public Func<object>? Beside { get; init; }

    /// <summary>Gets what makes the view.</summary>
    public Func<object> View { get; } = view;

    /// <summary>Gets or sets a value indicating whether something may have changed since the last read, or nothing was read whole yet.</summary>
    internal bool IsStale { get; set; } = true;

    /// <summary>Gets or sets when the last read that worked began, by the clock's timestamp.</summary>
    internal long ReadAt { get; set; }

    /// <summary>Gets or sets the last event that what was read holds for sure.</summary>
    internal long HoldsTo { get; set; }

    private bool _on;

    /// <summary>Tells the view model when it starts or stops being seen and live.</summary>
    /// <param name="on">Whether it is.</param>
    internal void Tell(bool on)
    {
        if (on != _on)
        {
            _on = on;
            Model.Shown(on);
        }
    }

    /// <summary>Gets or sets a value indicating whether it is the one on the screen.</summary>
    public bool IsShown
    {
        get;
        set
        {
            if (value)
            {
                Opened = this;
            }

            Set(ref field, value);
        }
    }

    /// <summary>Gets this page once it was on the screen, else null: its view is made when it first shows, and stays.</summary>
    public PhonePage? Opened { get; private set => Set(ref field, value); }
}
