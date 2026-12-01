using Aw.Kernel;

namespace Aw.Sindri.Core.Home;

/// <summary>The read port the wake sweep uses to see whether a snoozed row's source has new activity (home spec §5.3, §5.4).</summary>
public interface IHomeActivityReader
{
    /// <summary>What the source of <paramref name="row"/> shows now.</summary>
    /// <param name="row">The snoozed row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The latest observation; <see cref="HomeActivityKind.None"/> when the source is quiet or can't say.</returns>
    public ValueTask<Result<HomeActivity>> Latest(HomeRow row, CancellationToken cancellationToken);
}
