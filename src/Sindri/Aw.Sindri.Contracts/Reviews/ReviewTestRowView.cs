namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One test plan row and the items it verifies.</summary>
public sealed record ReviewTestRowView(string Id, string Text, IReadOnlyList<string> Verifies, bool Ticked);
