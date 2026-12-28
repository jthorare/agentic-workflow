using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>Cmd+click (Ctrl+click off macOS) on a PR, file, diff line, comment or CI check puts a citation in the chat input (#5525 R3).</summary>
internal sealed partial class ReviewPageView
{
    private static bool IsCiteClick(PointerPressedEventArgs e, Visual relativeTo)
    {
        var wanted = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        return e.KeyModifiers.HasFlag(wanted) && e.GetCurrentPoint(relativeTo).Properties.IsLeftButtonPressed;
    }

    private static bool IsTitle(Visual node) => node is TextBlock t && string.Equals(t.Name, "ReviewTitle", StringComparison.Ordinal);

    private void OnCitePress(object? sender, PointerPressedEventArgs e)
    {
        if (Page is not { } page || e.Source is not Visual source || !IsCiteClick(e, this))
        {
            return;
        }

        var nodes = source.GetSelfAndVisualAncestors().ToList();
        if (nodes.Exists(IsTitle))
        {
            page.CitePull();
            e.Handled = true;
        }
        else if (ReviewCitationTargets.Of(nodes.Select(static n => (n as StyledElement)?.DataContext)) is { } citation)
        {
            page.Chat.Cite(citation);
            e.Handled = true;
        }
    }

    private void HookCitations() => AddHandler(PointerPressedEvent, OnCitePress, RoutingStrategies.Tunnel);
}
