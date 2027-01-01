using Aw.Kernel.Services;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Features.RemoteAccess;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the remote access slices (boards PR 13): status, on, off, mint a pair code, revoke a device, and the remote port's own pair and session.</summary>
internal static class RemoteAccessServiceCollectionExtensions
{
    /// <summary>Adds the remote access slices.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddRemoteAccess(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddSingleton<RemoteSwitch>().AddScoped<RemoteStatusReader>()
            .AddScoped<IValidator<GetRemoteStatusRequest>, AcceptAllValidator<GetRemoteStatusRequest>>()
            .AddQuery<GetRemoteStatusRequest, RemoteStatusResponse, GetRemoteStatusService>()
            .AddScoped<IValidator<GetRemoteSessionRequest>, AcceptAllValidator<GetRemoteSessionRequest>>()
            .AddQuery<GetRemoteSessionRequest, RemoteSessionResponse, GetRemoteSessionService>()
            .AddScoped<IValidator<GetRemoteAppAssetRequest>, AcceptAllValidator<GetRemoteAppAssetRequest>>()
            .AddQuery<GetRemoteAppAssetRequest, Core.Remote.RemoteAppAsset, GetRemoteAppAssetService>()
            .AddScoped<IValidator<TurnRemoteOnRequest>, AcceptAllValidator<TurnRemoteOnRequest>>()
            .AddCommand<TurnRemoteOnRequest, RemoteStatusResponse, TurnRemoteOnService>()
            // a command that holds the gate (one waiting for a locked ledger, say) must not keep the port open; RemoteSwitch keeps an off and an on apart
            .AddScoped<IValidator<TurnRemoteOffRequest>, AcceptAllValidator<TurnRemoteOffRequest>>()
            .AddUngatedCommand<TurnRemoteOffRequest, RemoteStatusResponse, TurnRemoteOffService>()
            .AddScoped<IValidator<MintPairCodeRequest>, AcceptAllValidator<MintPairCodeRequest>>()
            .AddCommand<MintPairCodeRequest, MintPairCodeResponse, MintPairCodeService>()
            // a lost phone's own long command holds the gate; its write is one ledger transaction, as a pairing's is
            .AddScoped<IValidator<RevokeDeviceRequest>, AcceptAllValidator<RevokeDeviceRequest>>()
            .AddUngatedCommand<RevokeDeviceRequest, RevokeDeviceResponse, RevokeDeviceService>()
            .AddSingleton<PhoneSends>().AddSingleton<IPhoneSends>(static sp => sp.GetRequiredService<PhoneSends>())
            .AddScoped<IValidator<SetPushAddressRequest>, AcceptAllValidator<SetPushAddressRequest>>()
            .AddCommand<SetPushAddressRequest, PushAddressResponse, SetPushAddressService>()
            .AddScoped<IValidator<ClearPushAddressRequest>, AcceptAllValidator<ClearPushAddressRequest>>()
            .AddCommand<ClearPushAddressRequest, PushAddressResponse, ClearPushAddressService>()
            .AddScoped<PairedNotice>()
            .AddScoped<IValidator<PairDeviceRequest>, AcceptAllValidator<PairDeviceRequest>>()
            .AddIssue<PairDeviceRequest, PairDeviceResponse, PairDeviceService>()
            .AddScoped<IValidator<IssueSocketTicketRequest>, AcceptAllValidator<IssueSocketTicketRequest>>()
            .AddIssue<IssueSocketTicketRequest, IssueSocketTicketResponse, IssueSocketTicketService>();
    }
}
