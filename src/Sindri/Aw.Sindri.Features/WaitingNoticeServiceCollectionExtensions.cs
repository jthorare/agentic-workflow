using Aw.Kernel.Services;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Features.Banners;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Features.WaitingNotice;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers what tells the owner that something waits, and the banner's switch (issue 3026).</summary>
internal static class WaitingNoticeServiceCollectionExtensions
{
    internal static IServiceCollection AddWaitingNotices(this IServiceCollection services) => services
        .AddScoped<WaitingBoards>()
        .AddScoped<IWaitingTeller, WaitingBanner>()
        .AddSingleton<IWaitingTeller>(static sp => sp.GetRequiredService<PhoneSends>())   // why singleton: a scope would dispose it, and its open sends, after each look
        .AddScoped<IService<TellWaitingRequest, TellWaitingResponse>, TellWaitingService>()
        .AddScoped<IValidator<SetBannersRequest>, AcceptAllValidator<SetBannersRequest>>().AddCommand<SetBannersRequest, BannersResponse, SetBannersService>()
        .AddScoped<IValidator<GetBannersRequest>, AcceptAllValidator<GetBannersRequest>>().AddQuery<GetBannersRequest, BannersResponse, GetBannersService>();
}
