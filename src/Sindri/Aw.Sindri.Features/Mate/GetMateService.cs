using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands: its agent runs (natively in Rex or in tmux) or it doesn't, and the forwarder's port. A read: it starts nothing.</summary>
[AwQuery]
internal sealed class GetMateService(
    MateSeat seat,
    IMateForwarder forwarder,
    ICallerContextAccessor callers,
    IMateRecordStore records,
    MateSight? sight = null) : IService<GetMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(GetMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("the Mate's status needs a caller");
        }

        var status = seat.Status(await seat.Find(cancellationToken).ConfigureAwait(false), forwarder.Port);
        var running = string.Equals(status.State, "running", StringComparison.Ordinal);
        if (running && records.Load() is { IsSuccess: true, Value: { } record })
        {
            var current = sight is null ? record : (await sight.Read(record, cancellationToken).ConfigureAwait(false)).Record;
            status = status.With(current);
        }

        return status.SeenBy(caller);
    }
}
