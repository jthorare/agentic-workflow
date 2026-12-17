using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A session's link was removed.</summary>
/// <param name="Session">The session's id.</param>
public sealed record SessionUnlinked(SessionId Session);
