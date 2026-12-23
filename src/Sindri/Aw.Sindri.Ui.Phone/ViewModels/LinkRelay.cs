using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Brings the link's changes to the UI thread. The link tells them on its own threads and in order, but a post can be overtaken by a change told on the UI
/// thread, so only the computer is passed on and the reader asks the link where it stands.
/// </summary>
internal sealed class LinkRelay : ILinkObserver
{
    private readonly UiContext _ui = new();

    /// <summary>Gets or sets who is told, on the UI thread, that a computer's link changed.</summary>
    internal Action<ComputerId>? Listener { get; set; }

    /// <summary>Gets or sets who is told at once, on the link's thread, which step a computer's link begins. The link waits for it before it takes the step.</summary>
    internal Action<ComputerId, LinkPhase>? Before { get; set; }

    /// <inheritdoc />
    void ILinkObserver.Changed(ComputerId computer, LinkState state)
    {
        Before?.Invoke(computer, state.Phase);
        _ui.PostOrInline(() => Listener?.Invoke(computer));
    }
}
