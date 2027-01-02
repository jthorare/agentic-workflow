using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>One thing that waits for an answer. The Needs You tab and a board's card show the same one.</summary>
internal sealed partial class NeedsYouCardView : UserControl
#pragma warning restore MA0182
{
    /// <summary>Gets what lays out one question's answers.</summary>
    public static FuncTemplate<Panel?> Answers { get; } = new(static () => new AnswerRow());

    public NeedsYouCardView()
    {
        InitializeComponent();
    }

    // why: the box shows only once its binding has run, and a hidden one takes no focus, which is what opens the keyboard
    private void OnWrite(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => _ = Words.Focus(), DispatcherPriority.Loaded);
}
