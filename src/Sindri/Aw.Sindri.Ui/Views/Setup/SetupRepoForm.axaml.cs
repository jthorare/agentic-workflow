using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Setup;

namespace Aw.Sindri.Ui.Views.Setup;

#pragma warning disable MA0182 // why: the step row places it in XAML, which the analyzer can't see
/// <summary>The repo step's form: a click, key or drop only calls the view model; the view model asks where focus goes.</summary>
internal sealed partial class SetupRepoForm : UserControl
{
    private SetupRepoFormViewModel? _form;

    public SetupRepoForm()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _form?.FocusRequested -= OnFocusRequested;
        _form = DataContext as SetupRepoFormViewModel;
        _form?.FocusRequested += OnFocusRequested;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _form is { IsScanning: true }) { _form.StopScan(); e.Handled = true; return; }
        if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != KeyModifiers.None && _form is { CanAdd: true }) { e.Handled = true; _ = _form.Add(CancellationToken.None); return; }
        base.OnKeyDown(e);
    }

    private void OnFocusRequested(object? sender, SetupFocusEventArgs e) => Dispatcher.UIThread.Post(() => SetupRepoPath.Focus(), DispatcherPriority.Input);
    private void OnStopScan(object? sender, RoutedEventArgs e) => _form?.StopScan();
    private void OnBrowse(object? sender, RoutedEventArgs e) => _ = _form?.Browse(CancellationToken.None);
    private void OnAdd(object? sender, RoutedEventArgs e) => _ = _form?.Add(CancellationToken.None);
    private void OnOtherFolder(object? sender, RoutedEventArgs e) => _ = _form?.LookInAnotherFolder(CancellationToken.None);
    private void OnRetryScan(object? sender, RoutedEventArgs e) => _ = _form?.RetryScan(CancellationToken.None);
    private void OnDragLeave(object? sender, DragEventArgs e) => Classes.Set("drop-active", value: false);

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var accepts = _form is { IsAvailable: true } && SetupDropPaths.HasFolders(e.DataTransfer);
        e.DragEffects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        Classes.Set("drop-active", accepts);
        if (accepts) { e.Handled = true; }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        Classes.Set("drop-active", value: false);
        if (_form is { IsAvailable: true } && SetupDropPaths.Extract(e.DataTransfer) is { Length: > 0 } paths) { _form.DropFolders(paths); e.Handled = true; }
    }

    private void OnPathKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _form is { CanAdd: true }) { e.Handled = true; _ = _form.Add(CancellationToken.None); }
    }
}
#pragma warning restore MA0182
