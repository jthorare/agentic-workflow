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
    }

    private void Hush() => LayoutUpdated -= OnSettled;

    private void OnSettled(object? sender, EventArgs e) => _spoken?.Look();
}
