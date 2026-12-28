using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>One read of a session's conversation.</summary>
/// <param name="Chat">The messages and the state: "working", "idle", "asking", "ended" or "unknown".</param>
/// <param name="CanSend">False for a session that Sindri can't type into, as one in a person's own tmux.</param>
internal sealed record SessionRead(MateMessagesView Chat, bool CanSend = true);
