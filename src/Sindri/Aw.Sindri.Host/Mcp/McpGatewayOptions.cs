namespace Aw.Sindri.Host.Mcp;

/// <summary>The timings of <see cref="McpGatewayBridge"/> (Executor MCP layer, PR 3): bounded exponential backoff and the deadline of one call.</summary>
/// <param name="FirstDelay">The wait before the first retry; each retry doubles it.</param>
/// <param name="MaxDelay">The longest wait between two tries.</param>
/// <param name="CallDeadline">How long one request is retried before the client gets SND-GW-002.</param>
/// <param name="PollInterval">How often to poll older servers without a catalog stream.</param>
/// <param name="TryTimeout">The cap on one HTTP try, so a hung connection counts as a failure.</param>
internal sealed record McpGatewayOptions(TimeSpan FirstDelay, TimeSpan MaxDelay, TimeSpan CallDeadline, TimeSpan PollInterval, TimeSpan TryTimeout)
{
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>100 ms doubling to 5 s, a 30 s deadline, a 2 s catalog poll and a 20 s cap per try.</summary>
    internal static McpGatewayOptions Default { get; } = new(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(20));
}
