using Aw.Kernel.Providers;

namespace Aw.Sindri.Core.Usage;

/// <summary>What is known about how much of one provider is left.</summary>
/// <param name="Provider">'codex' or 'claude-code'.</param>
/// <param name="State">Whether there is a figure.</param>
/// <param name="ObservedAt">When the provider reported it, or null with no figure.</param>
/// <param name="Windows">The windows it reported; empty with no figure.</param>
public sealed record ProviderUsageLimit(string Provider, UsageLimitState State, DateTimeOffset? ObservedAt, IReadOnlyList<ProviderWindow> Windows);
