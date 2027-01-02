namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The incident source's answer: none exists yet, so it reads not-configured (additive: a 'reason' beside the spec's state and items).</summary>
/// <param name="State">The state word.</param>
/// <param name="Reason">The recorded-limit word.</param>
/// <param name="Items">The incidents found.</param>
public sealed record HistoryIncidents(SearchedState State, string Reason, IReadOnlyList<string> Items);
