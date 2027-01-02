using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Projects;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Projects tab: the list, the picked project beside it or over it, and the sheet that adds one.</summary>
internal sealed partial class ProjectsView : UserControl
{
    private ProjectsViewModel? _tab;
    private bool _wasPage;
    private string? _opened;

    public ProjectsView()
    {
        InitializeComponent();
        Beside.ItemTemplate = new FuncDataTemplate<PhoneProjectSheetViewModel>(static (_, _) => new ProjectSheetView());
        PickList.Follow(this, new PickListParts(Rows, Rows, Side, Beside), () => (DataContext as ProjectsViewModel)?.Panes);
        DataContextChanged += (_, _) => Follow(DataContext as ProjectsViewModel);
    }

    private void Follow(ProjectsViewModel? tab)
    {
        if (_tab is { } old)
        {
            old.PropertyChanged -= OnTab;
            old.Panes.PropertyChanged -= OnPanes;
        }

        _tab = tab;
        if (tab is not null)
        {
            tab.PropertyChanged += OnTab;
            tab.Panes.PropertyChanged += OnPanes;
            ShowAdd();
        }
    }

    private void OnTab(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(ProjectsViewModel.Add), StringComparison.Ordinal))
        {
            ShowAdd();
        }
    }

    private void ShowAdd()
    {
        if (_tab is not { } tab)
        {
            return;
        }

        if (tab.Add is { } add)
        {
            var sheet = new ProjectAddSheet { DataContext = add };
            sheet.Discarded += (_, _) => tab.DropAdd();
            AddHost.Present(AddButton, "Add project", sheet, tab.CloseAdd, () => AddButton);
        }
        else if (AddHost.IsVisible)
        {
            AddHost.Dismiss();
        }
    }

    // why: a page that opens over the rows takes the focus along, and "Back" gives it to the row it came from, so that VoiceOver and a keyboard stay in place
    private void OnPanes(object? sender, PropertyChangedEventArgs e)
    {
        if (_tab?.Panes is not { } panes || panes.IsPage == _wasPage)
        {
            return;
        }

        _wasPage = panes.IsPage;
        if (!panes.IsWide)
        {
            _opened = _wasPage ? panes.Picked?.Id : _opened;
            Dispatcher.UIThread.Post(MoveFocus, DispatcherPriority.Background);
        }
    }

    // why: a box that is being typed in keeps its keyboard
    private void MoveFocus()
    {
        if (_tab?.Panes is { IsWide: false } panes && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox)
        {
            _ = (panes.IsPage ? BackButton : RowOf(_opened))?.Focus();
        }
    }

    private Button? RowOf(string? id)
    {
        var at = _tab?.Lines.ToList().FindIndex(l => l is PhoneProjectRow row && string.Equals(row.Id, id, StringComparison.Ordinal)) ?? -1;
        return at < 0 ? null : (Rows.ContainerFromIndex(at) as ContentPresenter)?.Child as Button;
    }
}
