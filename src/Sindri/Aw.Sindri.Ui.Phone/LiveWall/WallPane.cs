using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>One terminal on the wall, with the line above it that says whose it is.</summary>
/// <param name="view">What draws the terminal.</param>
/// <param name="tools">Its "Type" and "Fit to phone".</param>
/// <param name="keys">Its key row, which shows while the pane is typed in.</param>
internal sealed class WallPane(Control? view, Control? tools, Control? keys) : ObservableObject
{
    /// <summary>Gets what opens the chat with this session, or null for one without a chat.</summary>
    public PhoneCommand? Chat { get; set; }

    /// <summary>Gets the terminal.</summary>
    public Control? View { get; } = view;

    /// <summary>Gets the terminal's two buttons.</summary>
    public Control? Tools { get; } = tools;

    /// <summary>Gets the two buttons while they stand on the pane's own row, or null.</summary>
    public Control? HeadTools => IsAlone ? null : Tools;

    /// <summary>Gets or sets a value indicating whether it is the only pane. The pills name it then, and hold its buttons.</summary>
    public bool IsAlone
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(HeadTools));
        }
    }

    /// <summary>Gets the terminal's key row.</summary>
    public Control? Keys { get; } = keys;

    /// <summary>Gets or sets a value indicating whether the pane is marked as the one that is typed in.</summary>
    public bool IsTyped { get; set => Set(ref field, value); }

    /// <summary>Gets the session's name.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the session's state in words.</summary>
    public string State { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the colour of the state's dot.</summary>
    public PhoneTone Tone { get; private set => Set(ref field, value); }

    /// <summary>Gets what the line over the terminal says; empty when nothing waits.</summary>
    public PaneAsk Ask { get; private set => Set(ref field, value); } = PaneAsk.None;

    internal void Say(string name, string state, PhoneTone tone, PaneAsk ask) => (Name, State, Tone, Ask) = (name, state, tone, ask);
}
