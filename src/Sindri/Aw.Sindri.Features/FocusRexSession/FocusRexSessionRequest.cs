using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>Open in Rex (boards spec D6; POST /sindri/rex/focus, 'sindri session focus-rex'): the owner's. Asks the Rex CLI to focus one block; the id passes <see cref="Core.Sessions.RexBlockId"/> first and is never passed to Rex as a flag.</summary>
/// <param name="Block">The Rex block id: 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..'.</param>
internal sealed record FocusRexSessionRequest(string Block) : ICommand<FocusRexSessionResponse>;
