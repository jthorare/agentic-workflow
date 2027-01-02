using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A run of a hands-off card whose cancel was not delivered.</summary>
/// <param name="Run">The run.</param>
/// <param name="Code">The code the cancel failed with.</param>
/// <param name="Message">Why, in words.</param>
public sealed record BoardCardRunLeft(WorkflowRunId Run, string Code, string Message)
{
    /// <inheritdoc />
    public override string ToString() => "BoardCardRunLeft(hidden)";
}
