using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Sindri;

/// <summary>A terminal's socket that finds out why a dial was refused.</summary>
internal sealed class RefusedTerminals(ITerminalConnector socket, HttpClient sindri, TimeProvider clock) : ITerminalConnector
{
    /// <summary>Gets the client that asks.</summary>
    internal HttpClient Sindri => sindri;

    /// <summary>Gets what bounds the question.</summary>
    internal TimeProvider Clock => clock;

    /// <inheritdoc />
    public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken) => socket.Connect(open, cancellationToken);
}
