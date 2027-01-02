namespace Aw.Sindri.Contracts;

/// <summary>What is known about one provider.</summary>
/// <param name="Provider">'codex' or 'claude-code'.</param>
/// <param name="State">'ok', 'missing' or 'unreadable'.</param>
/// <param name="ObservedAt">When the provider reported it, or null.</param>
/// <param name="Windows">The windows it reported.</param>
public sealed record UsageProviderView(string Provider, string State, DateTimeOffset? ObservedAt, IReadOnlyList<UsageWindowView> Windows);
