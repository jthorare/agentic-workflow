using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Needs You tab.</summary>
internal sealed partial class NeedsYouView : UserControl
{
    /// <summary>Gets what lays out one question's answers.</summary>
    public static FuncTemplate<Panel?> Answers { get; } = new(static () => new AnswerRow());

    public NeedsYouView()
    {
        InitializeComponent();
        PickList.Follow(this, () => (DataContext as NeedsYouViewModel)?.Panes);
    }
}
