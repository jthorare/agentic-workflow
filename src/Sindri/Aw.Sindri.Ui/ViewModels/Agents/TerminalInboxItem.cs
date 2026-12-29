using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>One message out of the <see cref="TerminalInbox"/>.</summary>
/// <param name="Message">The server's message.</param>
/// <param name="Grid">A frame's parsed grid; null for a `ready`.</param>
internal sealed record TerminalInboxItem(TerminalServerMessage Message, TerminalGrid? Grid);
