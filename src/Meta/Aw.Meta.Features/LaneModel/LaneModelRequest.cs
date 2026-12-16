namespace Aw.Meta.Features.LaneModel;

/// <summary>The LaneModel request: move a live Claude lane to another Claude model in place.</summary>
/// <param name="Lane">The lane, as named in the team config.</param>
/// <param name="Model">The model, as listed in routing.models.claude-code.</param>
/// <param name="Text">The line typed after the switch; null means the default resume line.</param>
/// <param name="NoResume">Whether to type no resume line.</param>
/// <param name="DryRun">Whether to print the steps and send nothing.</param>
public sealed record LaneModelRequest(string Lane, string Model, string? Text, bool NoResume, bool DryRun);
