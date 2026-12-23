using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Starts the Centralized Mate, or replaces the one that runs (Boards PR 8). It resumes the Mate's last conversation when the record names one the agent
/// can resume, and begins a new one when the request asks for that or nothing can be resumed (issue 5966). Starts run one at a time for the whole process.
/// </summary>
internal sealed class RestartMateService(MateRunner runner, ICallerContextAccessor callers) : IService<RestartMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(RestartMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("starting the Mate needs a caller");
        }

        await MateStartGate.One.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await runner.Replace(request.Fresh ? null : runner.Last(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }
}
