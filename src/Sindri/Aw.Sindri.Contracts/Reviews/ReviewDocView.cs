namespace Aw.Sindri.Contracts.Reviews;

/// <summary>The claimed design doc and its item tree.</summary>
public sealed record ReviewDocView(string Id, string Title, string Path, IReadOnlyList<ReviewDocItemView> Items);
