using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Banners;

internal sealed class GetBannersService(IApprovedProfile profile) : IService<GetBannersRequest, BannersResponse>
{
    public async ValueTask<Result<BannersResponse>> Handle(GetBannersRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var live = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return live.IsError ? live.Error : new BannersResponse(NotificationSettings.ShowsBanners(live.Value?.Profile.Notifications));
    }
}
