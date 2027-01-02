using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>The open launches at the daily cap (GET /sindri/quota/extra-usage; a person only).</summary>
public sealed record ListExtraUsageRequest : IQuery<ExtraUsageList>;
