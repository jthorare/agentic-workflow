using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The clicks of a column's skill flyout (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnOpenColumnSkill(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BoardColumnViewModel column } && DataContext is BoardHubViewModel hub)
        {
            await hub.OpenColumnSkillAsync(column, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSaveColumnSkill(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ColumnSkillViewModel skill } && DataContext is BoardHubViewModel hub)
        {
            await hub.SaveColumnSkillAsync(skill.Column, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRemoveColumnSkill(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ColumnSkillViewModel skill } && DataContext is BoardHubViewModel hub)
        {
            await hub.RemoveColumnSkillAsync(skill.Column, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155

    // why: a list's popup that closes can hand the focus to the button that opened the menu, where Tab leaves the menu and Escape no longer closes it
    private void OnColumnSkillListClosed(object? sender, EventArgs e)
    {
        if (sender is ComboBox { IsEffectivelyVisible: true } list)
        {
            _ = list.Focus();
        }
    }
}
