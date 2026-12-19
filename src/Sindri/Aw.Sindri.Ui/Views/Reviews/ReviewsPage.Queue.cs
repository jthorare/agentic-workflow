using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The Reviews page (<see cref="ReviewsPage"/>, continued): the sidebar entries, the repo headings (fold, menu, drag to reorder) and the hidden-repo buttons. Each handler calls one view-model method.</summary>
internal sealed partial class ReviewsPage
{
    private const string DragRepoFormat = "aw.sindri.reviews.repo";
    private const double DragThreshold = 8;

    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressed;
    private string? _dragRepo;

    private void OnBoardClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewBoardEntryViewModel entry } && Page is { } page)
        {
            _ = page.SelectBoard(entry.Board);
            e.Handled = true;
        }
    }

    private void OnRepoFold(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewRepoViewModel repo } && Page is { } page)
        {
            _ = page.ToggleFold(repo);
            e.Handled = true;
        }
    }

    private void OnUnhideRepo(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: string repo } && Page is { } page)
        {
            _ = page.UnhideRepo(repo);
            e.Handled = true;
        }
    }

    private void OnRepoMenuTop(object? sender, RoutedEventArgs e) => FromMenu(sender, static (page, repo) => page.MoveToTop(repo));

    private void OnRepoMenuUp(object? sender, RoutedEventArgs e) => FromMenu(sender, static (page, repo) => page.MoveUp(repo));

    private void OnRepoMenuDown(object? sender, RoutedEventArgs e) => FromMenu(sender, static (page, repo) => page.MoveDown(repo));

    private void OnRepoMenuReset(object? sender, RoutedEventArgs e) => FromMenu(sender, static (page, _) => page.ResetOrder());

    private void OnRepoMenuHide(object? sender, RoutedEventArgs e) => FromMenu(sender, static (page, repo) => page.HideRepo(repo));

    // The menu belongs to the heading, so its items inherit the heading's repo as their data context (PlacementTarget is not set for a menu opened by the keyboard).
    private void FromMenu(object? sender, Func<ReviewsPageViewModel, string, Task> act)
    {
        if (Page is { } page && sender is MenuItem { DataContext: ReviewRepoViewModel repo })
        {
            _ = act(page, repo.Repo);
        }
    }

    // The page watches the pointer for a drag that starts on a repo heading. The fold button inside the heading handles its own press, so the press is read on its way down (tunnel) and the
    // moves and the release are read even when the button took them (handled events too).
    private void WatchRepoDrag()
    {
        AddHandler(PointerPressedEvent, OnPointerPressedAnywhere, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnPointerMovedAnywhere, RoutingStrategies.Bubble | RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerReleasedAnywhere, RoutingStrategies.Bubble | RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerCaptureLostAnywhere, RoutingStrategies.Bubble | RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void OnPointerPressedAnywhere(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source && HeadingOf(source) is { DataContext: ReviewRepoViewModel repo } heading && e.GetCurrentPoint(heading).Properties.IsLeftButtonPressed)
        {
            (_dragRepo, _dragStart, _dragPressed) = (repo.Repo, e.GetPosition(this), e);
        }
    }

    private void OnPointerMovedAnywhere(object? sender, PointerEventArgs e)
    {
        if (_dragRepo is not { } repo || _dragStart is not { } start || _dragPressed is not { } pressed)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ClearDrag();
            return;
        }

        var at = e.GetPosition(this);
        if (Math.Abs(at.X - start.X) < DragThreshold && Math.Abs(at.Y - start.Y) < DragThreshold)
        {
            return;
        }

        ClearDrag();
        _ = StartDrag(pressed, repo);
    }

    private void OnPointerReleasedAnywhere(object? sender, PointerReleasedEventArgs e) => ClearDrag();

    private void OnPointerCaptureLostAnywhere(object? sender, PointerCaptureLostEventArgs e) => ClearDrag();

    // The repo heading a visual sits in, or null.
    private static Border? HeadingOf(Visual visual)
        => visual.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Classes.Contains("repo-heading"));

    private void ClearDrag() => (_dragRepo, _dragStart, _dragPressed) = (null, null, null);

    private static async Task StartDrag(PointerPressedEventArgs pressed, string repo)
    {
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(DragRepoFormat + ":" + repo));
        _ = await DragDrop.DoDragDropAsync(pressed, transfer, DragDropEffects.Move).ConfigureAwait(true);
    }

    private static void OnRepoDragOver(object? sender, DragEventArgs e)
    {
        var ours = Dragged(e) is not null;
        e.DragEffects = ours ? DragDropEffects.Move : DragDropEffects.None;
        if (ours && sender is Border heading)
        {
            heading.Classes.Set("drop-target", value: true);
        }
    }

    private static void OnRepoDragLeave(object? sender, DragEventArgs e)
    {
        if (sender is Border heading)
        {
            heading.Classes.Set("drop-target", value: false);
        }
    }

    private void OnRepoDrop(object? sender, DragEventArgs e)
    {
        if (sender is not Border { DataContext: ReviewRepoViewModel target } heading)
        {
            return;
        }

        heading.Classes.Set("drop-target", value: false);
        if (Dragged(e) is { } repo && Page is { } page)
        {
            _ = page.MoveOnto(repo, target.Repo);
            e.Handled = true;
        }
    }

    // The repo named by a drag of one of our headings; null for any other drag.
    private static string? Dragged(DragEventArgs e)
    {
        var text = e.DataTransfer.TryGetText();
        return text is not null && text.StartsWith(DragRepoFormat + ":", StringComparison.Ordinal) ? text[(DragRepoFormat.Length + 1)..] : null;
    }
}
