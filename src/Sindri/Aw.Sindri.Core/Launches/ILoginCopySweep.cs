namespace Aw.Sindri.Core.Launches;

/// <summary>Removes the sign-in copies that no live session uses: what a crash, or a session that ended on its own, left behind.</summary>
public interface ILoginCopySweep
{
    /// <summary>Sweeps once.</summary>
    /// <param name="cancellationToken">Cancels the view reads.</param>
    /// <returns>How many copies were removed; 0 while the views are behind.</returns>
    public ValueTask<int> Sweep(CancellationToken cancellationToken);
}
