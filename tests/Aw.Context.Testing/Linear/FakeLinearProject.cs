namespace Aw.Context.Testing.Linear;

/// <summary>A project of the stateful fake Linear, read-only (names and keys, not ids, for the things it points at).</summary>
/// <param name="Id">The project id (the client's, when projectCreate sent one).</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The short summary; empty when it has none, as Linear serves it.</param>
/// <param name="Lead">The lead's name, or null.</param>
/// <param name="StartDate">The planned start ('yyyy-MM-dd'), or null.</param>
/// <param name="TargetDate">The planned end ('yyyy-MM-dd'), or null.</param>
/// <param name="Teams">The keys of its teams.</param>
/// <param name="UpdatedAt">When it last changed (the fake's clock, ISO 8601).</param>
public sealed record FakeLinearProject(string Id, string Name, string Description, string? Lead, string? StartDate, string? TargetDate, IReadOnlyList<string> Teams, string UpdatedAt);
