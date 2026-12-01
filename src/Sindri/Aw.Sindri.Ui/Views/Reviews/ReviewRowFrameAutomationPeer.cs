using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The automation peer of <see cref="ReviewRowFrame"/>: invoking it opens the PR, so a screen reader and the UI driver can act on the row.</summary>
/// <param name="owner">The row.</param>
internal sealed class ReviewRowFrameAutomationPeer(ReviewRowFrame owner) : ControlAutomationPeer(owner), IInvokeProvider
{
    private readonly ReviewRowFrame _owner = owner;

    /// <inheritdoc />
    public void Invoke() => _owner.Invoke();
}
