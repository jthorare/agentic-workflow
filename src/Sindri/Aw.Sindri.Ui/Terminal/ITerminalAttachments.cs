#pragma warning disable MA0182 // the connector implements it with the fix
namespace Aw.Sindri.Ui.Terminal;

/// <summary>Sends a file a person pasted or dropped into a terminal to the Sindri that runs the session (POST /sindri/attachments), as bytes: that may be another computer.</summary>
internal interface ITerminalAttachments
{
    /// <summary>Keeps one file for the agent of a session.</summary>
    /// <param name="api">Sindri's address.</param>
    /// <param name="session">The session, '&lt;provider&gt;/&lt;id&gt;'.</param>
    /// <param name="name">The file's name, for its extension.</param>
    /// <param name="bytes">The file.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>The stored path, or why it was not kept.</returns>
    public Task<TerminalAttached> Keep(Uri api, string session, string name, byte[] bytes, CancellationToken cancellationToken);
}
