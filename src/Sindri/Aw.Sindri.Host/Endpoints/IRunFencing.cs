using Aw.Sindri.Features.GetStepMessage;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowRuns;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes workflow runs for a session caller with their free text inside the untrusted fence. A port for the same reason as <see cref="IProjectFencing"/>.</summary>
internal interface IRunFencing
{
    /// <summary>The run as a session reads it.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The JSON answer.</returns>
    public IResult Run(GetWorkflowRunResponse run);

    /// <summary>A step's last message as a session reads it.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The JSON answer.</returns>
    public IResult Message(GetStepMessageResponse message);

    /// <summary>A page of runs as a session reads it.</summary>
    /// <param name="runs">The page.</param>
    /// <returns>The JSON answer.</returns>
    public IResult Runs(ListWorkflowRunsResponse runs);
}
