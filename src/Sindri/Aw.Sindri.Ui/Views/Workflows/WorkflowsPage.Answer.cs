using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

// The answer buttons of a waiting step's question (issue 5813), and an ended step's last message (issue 6762).
internal sealed partial class WorkflowsPage
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnChooseAnswer(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CardReplyChoice choice } button && button.FindAncestorOfType<ItemsControl>()?.DataContext is NodeRunViewModel node)
        {
            await node.Answer(choice.Value, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnLoadLastMessage(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: StepMessageViewModel message })
        {
            await message.Load(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSendAnswer(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeRunViewModel node })
        {
            await node.Answer(node.AnswerDraft, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
