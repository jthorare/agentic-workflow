using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The form's warning about sessions already on the same work (<see cref="NewAgentFormViewModel"/>, continued; issue 6113).</summary>
#pragma warning disable MA0182 // why: the Agents page wires the form with its view (DG2)
internal sealed partial class NewAgentFormViewModel
{
    /// <summary>The warning about sessions already on the same work.</summary>
    public SimilarSessionsViewModel Similar { get; } = new();

    /// <summary>Raised when the person asks to go to one of them.</summary>
    internal event EventHandler<SessionOpenRequestedEventArgs>? SessionRequested;

    /// <summary>Raised when what the warning is made of has to be read again: the form opened, or a start left it open. While it stays open the shell reads by itself.</summary>
    internal event EventHandler? SimilarStale;

    /// <summary>Closes the form, keeping what was typed, and asks for a session the warning names.</summary>
    /// <param name="reference">The session's address, provider/id.</param>
    internal void GoToSession(string reference)
    {
        if (IsStarting)
        {
            return;
        }

        Close();
        SessionRequested?.Invoke(this, new SessionOpenRequestedEventArgs(new DeepLink(DeepLinkKind.Session, reference)));
    }

    // an old list may name a session that has ended, so it goes before the new one is asked for
    private void ForgetSimilar()
    {
        Similar.Forget();
        SimilarStale?.Invoke(this, EventArgs.Empty);
    }
}
