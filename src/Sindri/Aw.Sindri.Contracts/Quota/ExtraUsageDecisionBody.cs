namespace Aw.Sindri.Contracts.Quota;

/// <summary>The body of POST /sindri/quota/extra-usage-decision.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Action">Pause, Fallback or Approve.</param>
/// <param name="MaxMicroUsd">With Approve, the most the one request may cost, in millionths of a dollar.</param>
public sealed record ExtraUsageDecisionBody(string LaunchId, string Action, long? MaxMicroUsd = null)
{
    /// <summary>Stops the launch until the cap resets.</summary>
    public const string Pause = "Pause";
    /// <summary>Gives the work to another agent.</summary>
    public const string Fallback = "Fallback";
    /// <summary>Lets one request pass the cap.</summary>
    public const string Approve = "Approve";
}
