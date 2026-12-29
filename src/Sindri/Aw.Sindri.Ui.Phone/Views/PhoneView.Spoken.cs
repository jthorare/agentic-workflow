using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <content>Speaks the marked texts of the screen that shows, after each layout: a change of words or of what is hidden makes one.</content>
internal sealed partial class PhoneView
{
    private SpokenMarks? _spoken;

    private void Speak()
    {
        _spoken = DataContext is PhoneViewModel phone ? new SpokenMarks(this, phone.Voice, () => Shade.IsVisible) : null;
        LayoutUpdated += OnSettled;
        AddHandler(Button.ClickEvent, OnRetry);
    }

    private void Hush()
    {
        LayoutUpdated -= OnSettled;
        RemoveHandler(Button.ClickEvent, OnRetry);
    }

    // why: a click is raised before the button's command runs, so the command's end can still be waited for
    private void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button button && DataContext is PhoneViewModel phone)
        {
            PressAnswer.Hear(button, words =>
            {
                if (!Shade.IsVisible)
                {
                    phone.Voice.Say(words, urgent: true);
                }
            });
        }
    }

    private void OnSettled(object? sender, EventArgs e) => _spoken?.Look();
}
