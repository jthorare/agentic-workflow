using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.StopSession;

/// <summary>Names the commands an agent still runs, for the owner only: a command line may hold private text.</summary>
/// <param name="sessions">Finds the agent.</param>
/// <param name="processes">Reads its shells.</param>
/// <param name="scrubber">Removes secrets.</param>
/// <param name="callers">The caller.</param>
internal sealed class GetSessionCommandsService(StoppableSessions sessions, IAgentProcesses processes, ITextScrubber scrubber, ICallerContextAccessor callers)
    : IService<GetSessionCommandsRequest, GetSessionCommandsResponse>
{
    private const int Most = 3;
    private const int Longest = 60;

    public async ValueTask<Result<GetSessionCommandsResponse>> Handle(GetSessionCommandsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "reading what an agent runs") is { } refused)
        {
            return refused;
        }

        var found = await sessions.Find(request.Ref, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } agent)
        {
            return new GetSessionCommandsResponse([], More: 0);
        }

        return processes.Commands(agent.Session.Pid, agent.Session.StartTicks, cancellationToken) is { } commands
            ? new GetSessionCommandsResponse([.. commands.Take(Most).Select(Shown)], Math.Max(0, commands.Count - Most))
            : SindriErrors.SessionsUnavailable.With("the agent's processes can't be read");
    }

    // why: scrubbed before it is cut, or half a secret stays
    private string Shown(string command) => SafeText.Line(SafeText.Escape(scrubber.Scrub(command)), Longest);
}
