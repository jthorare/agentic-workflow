using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

#pragma warning disable MA0182 // why: only the card's template in BoardView.axaml makes it, and the rule doesn't read templates
/// <summary>The choices of the question a card's run asks, as buttons on the card.</summary>
internal sealed partial class BoardCardQuestion : UserControl
{
    public BoardCardQuestion()
    {
        InitializeComponent();
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnChoose(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardCardViewModel card || sender is not Button { DataContext: CardReplyChoice choice } button)
        {
            return;
        }

        var face = this.GetVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Focusable);
        await card.AnswerAsync(choice, CancellationToken.None).ConfigureAwait(true);

        // why: the buttons are off while the answer travels, and gone once it is in; someone who moved elsewhere keeps their place
        var now = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (now is null || ReferenceEquals(now, button))
        {
            var back = card.HasAnswerChoices ? (Control)button : face;
            _ = back?.Focus(NavigationMethod.Tab);
        }
    }
#pragma warning restore MA0155
}
#pragma warning restore MA0182
