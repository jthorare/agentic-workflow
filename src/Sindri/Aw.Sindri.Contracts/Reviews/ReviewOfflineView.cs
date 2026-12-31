namespace Aw.Sindri.Contracts.Reviews;

/// <summary>The cached page's note: when it was cached and the words.</summary>
public sealed record ReviewOfflineView(DateTimeOffset CachedAt, string Text);
