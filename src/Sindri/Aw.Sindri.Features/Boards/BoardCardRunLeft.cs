using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A run of a hands-off card whose cancel was not delivered.</summary>
/// <param name="Run">The run.</param>
/// <param name="Code">The code the cancel failed with.</param>
/// <param name="Message">Why, in words.</param>
internal sealed record BoardCardRunLeft(WorkflowRunId Run, string Code, string Message);
