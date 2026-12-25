using Aw.Sindri.Features.WaitForWorkflowRun;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a wait's answer for a session caller with the run's text inside the untrusted fence (issue 6379). A port for the same reason as <see cref="IReviewFencing"/>.</summary>
internal interface IWorkflowWaitFencing
{
    /// <summary>The fenced answer.</summary>
    /// <param name="answer">What the wait found.</param>
    /// <returns>The JSON result.</returns>
    public IResult Answer(WaitForWorkflowRunResponse answer);
}
