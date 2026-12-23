using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>Open in Rex (boards spec D6; POST /sindri/rex/focus, 'sindri session focus-rex'): a person's or an agent session's. Focuses an existing Rex block, or opens a Rex session attached to a live tmux-backed Sindri session.</summary>
/// <param name="Block">The Rex block id: 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..'.</param>
/// <param name="Session">Optional live session reference ('provider/id' or owned launch session id like 'snd-LCH-...') when the card has no existing Rex block.</param>
internal sealed record FocusRexSessionRequest(string? Block = null, string? Session = null) : ICommand<FocusRexSessionResponse>;
