namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>What the drafts folder holds now, for GET /status and the System page's self-heal line (#5152).</summary>
/// <param name="Count">How many drafts are there; a file that is not a draft (<c>SelfHealDraft.IsName</c>) is not counted.</param>
/// <param name="NewestAt">When the newest draft was written; null when there is none.</param>
/// <param name="Folder">The drafts folder's full path.</param>
/// <param name="Unreadable">True when the folder is there and can't be listed: the count is then 0 and means "not known".</param>
public sealed record SelfHealDraftsStatus(int Count, DateTimeOffset? NewestAt, string Folder, bool Unreadable = false);
