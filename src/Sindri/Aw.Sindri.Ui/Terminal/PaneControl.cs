using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Terminal;

/// <summary>What the terminal view's Stop and Interrupt call: Stop goes through the stop route, Interrupt through the open socket as the key C-c (no route).</summary>
internal sealed class PaneControl(ISessionStopper stopper, Func<Uri?> api, Func<CancellationToken, Task<bool>> interrupt) : ISessionControl
{
    /// <inheritdoc />
    public async Task<SessionStopAnswer> Stop(string sessionRef, CancellationToken cancellationToken) =>
        Named(sessionRef) is var (url, provider, id)
            ? await stopper.Stop(url, provider, id, cancellationToken).ConfigureAwait(true)
            : SessionStopAnswer.Failed("Sindri's address is unknown");

    /// <inheritdoc />
    public async Task<SessionCommandsView?> Commands(string sessionRef, CancellationToken cancellationToken) =>
        Named(sessionRef) is var (url, provider, id) ? await stopper.Commands(url, provider, id, cancellationToken).ConfigureAwait(true) : null;

    /// <inheritdoc />
    public Task<bool> Interrupt(string sessionRef, CancellationToken cancellationToken) => interrupt(cancellationToken);

    private (Uri Url, string Provider, string Id)? Named(string sessionRef)
    {
        var at = sessionRef.IndexOf('/', StringComparison.Ordinal);
        return at > 0 && api() is { } url ? (url, sessionRef[..at], sessionRef[(at + 1)..]) : null;
    }
}
