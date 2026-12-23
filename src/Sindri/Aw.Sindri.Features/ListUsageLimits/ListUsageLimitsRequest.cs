using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ListUsageLimits;

/// <summary>GET /sindri/usage-limits: how much of each provider is left.</summary>
public sealed record ListUsageLimitsRequest : IQuery<ListUsageLimitsResponse>;
