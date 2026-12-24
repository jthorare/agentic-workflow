using Aw.Sindri.Core.Graph.Resume;

namespace Aw.Sindri.Infrastructure.WorkflowResume;

/// <summary>AW_SINDRI_NO_WORKFLOW_RESUME=1 turns exact-once workflow resume off (issue 5252); unset or anything else leaves it on.</summary>
/// <param name="environment">Reads environment variables from the host's composition root.</param>
internal sealed class EnvWorkflowResumeSwitch(Func<string, string?> environment) : IWorkflowResumeSwitch
{
    /// <inheritdoc />
    public bool Off => string.Equals(environment("AW_SINDRI_NO_WORKFLOW_RESUME"), "1", StringComparison.Ordinal);
}
