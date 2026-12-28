using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.Attachments;

/// <summary>Whether a path may be pasted to an agent: a path holds digits, and a digit picks an option of a question.</summary>
public interface IAgentScreen
{
    /// <summary>Whether the session's screen shows an input box and no question.</summary>
    /// <param name="session">The session whose terminal takes the path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False also when the screen can't be read.</returns>
    public ValueTask<bool> TakesText(SessionRef session, CancellationToken cancellationToken);
}
