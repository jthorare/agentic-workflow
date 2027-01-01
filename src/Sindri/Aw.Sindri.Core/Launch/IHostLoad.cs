namespace Aw.Sindri.Core.Launch;

/// <summary>Reads how busy this computer is.</summary>
public interface IHostLoad
{
    /// <summary>The load now, or as it was a few seconds ago.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The load.</returns>
    public ValueTask<HostLoad> Read(CancellationToken cancellationToken);
}
