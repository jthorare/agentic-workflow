using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>What the run read takes beside the run itself.</summary>
/// <param name="Clock">The time a running step's length is counted to; null is the system's.</param>
/// <param name="Views">Names the card a run is about; null names it from the trigger alone.</param>
internal sealed record RunReadSources(TimeProvider? Clock = null, IViewReader? Views = null);
