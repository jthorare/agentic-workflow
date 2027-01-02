using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    public Task<Result<BannersView>> Banners(Uri api, CancellationToken cancellationToken);

    public Task<Result<BannersView>> SetBanners(Uri api, bool on, CancellationToken cancellationToken);
}
