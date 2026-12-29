using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// What answers a person's press of a "Try again" button. A read that fails again shows the words that already stood there, so nothing on the page
/// changes for VoiceOver to hear. A read that the app does by itself presses no button, so it says nothing again.
/// </summary>
internal static class PressAnswer
{
    /// <summary>The words that stand beside the button; the button's page binds them.</summary>
    public static readonly AttachedProperty<string?> SaysProperty = AvaloniaProperty.RegisterAttached<Button, string?>("Says", typeof(PressAnswer));

    /// <summary>Gets the words that stand beside the button.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The words, or null.</returns>
    public static string? GetSays(Button button) => button.GetValue(SaysProperty);

    /// <summary>Sets the words that stand beside the button.</summary>
    /// <param name="button">The button.</param>
    /// <param name="words">The words.</param>
    public static void SetSays(Button button, string? words) => button.SetValue(SaysProperty, words);

    /// <summary>Waits for the end of what a press started, and says the words if the button still shows: then it failed. Call it before the command runs.</summary>
    /// <param name="button">The pressed button; one that has no words is left alone.</param>
    /// <param name="say">What says them.</param>
    internal static void Hear(Button button, Action<string> say)
    {
        if (!button.IsSet(SaysProperty) || button.Command is not { } command)
        {
            return;
        }

        command.CanExecuteChanged += OnEnded;

        void OnEnded(object? sender, EventArgs e)
        {
            if (!command.CanExecute(button.CommandParameter))
            {
                return;   // it has only begun
            }

            command.CanExecuteChanged -= OnEnded;
            // why: a button whose page was taken off the app still calls itself visible
            if (TopLevel.GetTopLevel(button) is not null && button.IsEffectivelyVisible && GetSays(button) is { Length: > 0 } words)
            {
                say(words);
            }
        }
    }
}
