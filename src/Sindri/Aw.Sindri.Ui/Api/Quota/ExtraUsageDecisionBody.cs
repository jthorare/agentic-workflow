namespace Aw.Sindri.Ui.Api.Quota;

/// <summary>The body of POST /sindri/quota/extra-usage-decision.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Action">Pause, Fallback or Approve.</param>
/// <param name="MaxMicroUsd">With Approve, the most the one request may cost, in millionths of a dollar.</param>
internal sealed record ExtraUsageDecisionBody(string LaunchId, string Action, long? MaxMicroUsd = null)
{
    internal const string Pause = "Pause";
    internal const string Fallback = "Fallback";
    internal const string Approve = "Approve";
}
