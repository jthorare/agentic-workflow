using Aw.Kernel;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.HomeWake;

/// <summary>
/// The activity reader until collectors carry mentions and own-thread replies (#3276): it reports no activity, so an 'unless replied' snooze ends at its time.
/// </summary>
internal sealed class QuietHomeActivityReader : IHomeActivityReader
{
    public ValueTask<Result<HomeActivity>> Latest(HomeRow row, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<HomeActivity>>(new HomeActivity(HomeActivityKind.None, DateTimeOffset.MinValue, AddressedToOwner: false, HeadSha: null));
}
