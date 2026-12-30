using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The "Link branch" row (<see cref="BoardCardDetailPanel"/>, continued; issue 6830): Enter, the button, and where the keyboard focus goes.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private void OnLinkBranch(object? sender, RoutedEventArgs e) => _ = SubmitBranchLink();

    private void OnBranchKeyDown(object? sender, KeyEventArgs e) => SubmitOnEnter(e, SubmitBranchLink);

    private Task SubmitBranchLink() => SubmitLink(static (h, ct) => h.LinkBranch(ct), DetailBranchSection, DetailBranchBox, DetailNotesBox, static h => h.ShowLinkBranch);

    private void KeepBranchFocus() => KeepLinkFocus(DetailBranchSection, DetailNotesBox, static c => c.HasLinkedBranch);
}
