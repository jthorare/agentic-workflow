using Aw.Sindri.Core.Graph.Resume;

namespace Aw.Sindri.Host.Server;

/// <summary>AW_SINDRI_NO_WORKFLOW_RESUME=1 turns exact-once workflow resume off (issue 5252); unset or anything else leaves it on.</summary>
internal sealed class EnvWorkflowResumeSwitch(Func<string, string?> environment) : IWorkflowResumeSwitch
{
    public EnvWorkflowResumeSwitch()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    /// <inheritdoc />
    public bool Off => string.Equals(environment("AW_SINDRI_NO_WORKFLOW_RESUME"), "1", StringComparison.Ordinal);
}
