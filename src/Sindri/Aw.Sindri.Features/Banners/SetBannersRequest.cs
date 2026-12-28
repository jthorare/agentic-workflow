using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Banners;

/// <summary>Turns the banner for what waits on or off ('notifications.banners' in the profile). Any caller may, since it is undone in one click.</summary>
/// <param name="Banners">True for on.</param>
internal sealed record SetBannersRequest(bool Banners) : ICommand<BannersResponse>;
