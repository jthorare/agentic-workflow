namespace Aw.Sindri.Core.PhonePush;

/// <summary>The notifications that are on their way to the phones (port), for what changes who may get one.</summary>
public interface IPhoneSends
{
    /// <summary>A new review or a new round of review waits.</summary>
    public ValueTask TellPrReady(string repo, int number, string title, string summary, CancellationToken cancellationToken);

    /// <summary>A new question waits for the Mate.</summary>
    public ValueTask TellMateWaiting(string target, string title, string summary, CancellationToken cancellationToken);

    /// <summary>The widget's counts changed.</summary>
    public ValueTask TellWidgetRefresh(CancellationToken cancellationToken);

    /// <summary>After a device or its address changed: ends the sends to addresses that are out of use and drops what is kept about them.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Done, once those sends ended.</returns>
    public ValueTask Refresh(CancellationToken cancellationToken);

    /// <summary>Ends every open send: remote access goes off.</summary>
    /// <param name="cancellationToken">Cancels the wait for its turn.</param>
    /// <returns>Done, once they ended.</returns>
    public Task StopAll(CancellationToken cancellationToken);
}
