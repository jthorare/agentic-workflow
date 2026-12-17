using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>A reply in a comment's thread, before it is sent.</summary>
/// <param name="ParentId">The Linear id of the comment answered.</param>
/// <param name="Body">The reply as markdown, 1 to 65,536 characters.</param>
/// <param name="ClientId">The id the reply is created with; a retry sends the same one.</param>
public sealed record LinearReplyDraft(ExternalId ParentId, string Body, LinearClientId ClientId);
