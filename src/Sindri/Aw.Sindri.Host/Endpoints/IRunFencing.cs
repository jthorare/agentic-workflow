using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a run for a session caller with its outcome's sentence inside the untrusted fence. A port for the same reason as <see cref="IProjectFencing"/>.</summary>
internal interface IRunFencing
{
    /// <summary>The run as a session reads it.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The JSON answer.</returns>
    public IResult Run(GetWorkflowRunResponse run);
}
