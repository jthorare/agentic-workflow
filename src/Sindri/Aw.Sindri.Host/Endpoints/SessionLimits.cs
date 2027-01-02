using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Host.Endpoints;

internal static class SessionLimits
{
    internal static LimitEnd? ToDomain(Contracts.Resources.Http.LimitEnd? limit) =>
        limit is null ? null : new((LimitKind)limit.Kind, limit.Limit, limit.Peak,
            limit.Peaks is { } p ? new LimitPeaks(p.MemoryBytes, p.CpuPercent, p.Tasks, p.WallSeconds) : null);
}
