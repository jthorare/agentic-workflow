using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>One terminal on the wall, with the line above it that says whose it is.</summary>
/// <param name="view">What draws the terminal.</param>
internal sealed class WallPane(Control? view) : ObservableObject
{
    /// <summary>Gets the terminal.</summary>
    public Control? View { get; } = view;

    /// <summary>Gets the session's name.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the session's state in words.</summary>
    public string State { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the colour of the state's dot.</summary>
    public PhoneTone Tone { get; private set => Set(ref field, value); }

    internal void Say(string name, string state, PhoneTone tone) => (Name, State, Tone) = (name, state, tone);
}
