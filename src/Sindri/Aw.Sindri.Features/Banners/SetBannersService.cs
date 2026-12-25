using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.Banners;

internal sealed class SetBannersService(IProfileKeyWriter writer, IProfileTextParser parser) : IService<SetBannersRequest, BannersResponse>
{
    public ValueTask<Result<BannersResponse>> Handle(SetBannersRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(Write(request.Banners));
    }

    private Result<BannersResponse> Write(bool banners)
    {
        var plan = writer.Plan(NotificationSettings.BannersKey, banners ? "true" : "false");
        if (plan.IsError)
        {
            return plan.Error;
        }

        if (plan.Value.Changed && parser.Parse(plan.Value.Text, plan.Value.Path) is { IsError: true } parsed)
        {
            return parsed.Error;   // nothing was written
        }

        var saved = writer.Save(plan.Value);
        return saved.IsError ? saved.Error : new BannersResponse(banners);
    }
}
