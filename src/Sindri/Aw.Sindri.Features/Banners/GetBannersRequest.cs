using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Banners;

/// <summary>Whether the banner for what waits is on (GET /sindri/notifications).</summary>
internal sealed record GetBannersRequest : IQuery<BannersResponse>;
