using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Board;

#pragma warning disable CA1822, CS9113, IDE0060, MA0041 // why: a stub until the fix
/// <summary>The open decision of the card in the panel (issue 5251).</summary>
internal sealed class CardDecisionViewModel(ISindriApi api, TimeProvider clock, Action<Uri> acted) : ObservableObject
{
    public bool HasAsk => false;

    public IReadOnlyList<DecisionMove> Moves => [];

    public string Text { get; set; } = string.Empty;

    public bool IsPending => false;

    public string PendingText => string.Empty;

    public string ErrorText => string.Empty;

    public string DoneText => string.Empty;

    internal Task Follow(Uri? url, string? id, CancellationToken cancellationToken) => Task.CompletedTask;

    internal void Pick(DecisionMove move)
    {
    }

    internal Task Confirm(CancellationToken cancellationToken) => Task.CompletedTask;
}
#pragma warning restore CA1822, CS9113, IDE0060, MA0041
