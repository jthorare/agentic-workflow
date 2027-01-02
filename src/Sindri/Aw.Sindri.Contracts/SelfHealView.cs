namespace Aw.Sindri.Contracts;

/// <summary>The status' self-heal drafts (#5152): absent while there is none and the folder can be read.</summary>
/// <param name="Count">How many drafts are in the folder.</param>
/// <param name="NewestAt">When the newest one was written; null when there is none.</param>
/// <param name="Folder">The drafts folder's full path.</param>
/// <param name="Unreadable">True when Sindri can't list the folder, so the count is not known.</param>
public sealed record SelfHealView(int Count, DateTimeOffset? NewestAt, string Folder, bool Unreadable = false);
