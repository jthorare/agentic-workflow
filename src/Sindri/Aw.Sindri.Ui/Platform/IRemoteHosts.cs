using Aw.Kernel;

namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// Port: the hosts whose Sindri this app can show over ssh. The desktop head adapts the 'sindri remote' commands: it runs one
/// keeper per host it connects and closes every keeper's stdin when the app ends, which stops its ssh. A keeper started from a
/// terminal shows up through <see cref="List"/>. The views never see a process, a pair code or a token.
/// </summary>
public interface IRemoteHosts
{
    /// <summary>Raised for each state line a keeper this app started prints, and when it ends (any thread).</summary>
    public event EventHandler<RemoteHostChangedEventArgs>? Changed;

    /// <summary>Reads the added hosts and the ssh config suggestions.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The list, or why it can't be read.</returns>
    public ValueTask<Result<RemoteHostList>> List(CancellationToken cancellationToken);

    /// <summary>Starts a keeper for the host and waits for its first state other than connecting, or its end.</summary>
    /// <param name="host">The ssh host.</param>
    /// <param name="cancellationToken">Cancels the wait (the keeper keeps running).</param>
    /// <returns>The row to show, or why no keeper started (an invalid host, no 'sindri' installed).</returns>
    public ValueTask<Result<RemoteHostRow>> Connect(string host, CancellationToken cancellationToken);

    /// <summary>Stops the host's keeper, and with <paramref name="forget"/> removes its pairing from this computer.</summary>
    /// <param name="host">The ssh host.</param>
    /// <param name="forget">True to remove the pairing too.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>Success, or why it failed.</returns>
    public ValueTask<Result<Unit>> Disconnect(string host, bool forget, CancellationToken cancellationToken);
}
