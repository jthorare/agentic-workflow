using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.ListUsageLimits;

/// <summary>Asks each reader for its newest figure.</summary>
/// <param name="readers">One per provider that writes a figure on this computer.</param>
internal sealed class ListUsageLimitsService(IEnumerable<IUsageLimitReader> readers) : IService<ListUsageLimitsRequest, ListUsageLimitsResponse>
{
    /// <inheritdoc/>
    public ValueTask<Result<ListUsageLimitsResponse>> Handle(ListUsageLimitsRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ListUsageLimitsResponse>>(new ListUsageLimitsResponse([.. readers.Select(static r => r.Read())]));
}
