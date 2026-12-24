using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>The session that is now bound and what it is bound to.</summary>
/// <param name="Accepted">The command and the ledger sequence of its 'session.linked'.</param>
/// <param name="Session">The caller's own session id.</param>
/// <param name="Issue">The issue now linked, or null.</param>
/// <param name="Pr">The PR now linked, or null.</param>
/// <param name="Card">The card now linked, or null.</param>
internal sealed record BindAgentResponse(CommandAccepted Accepted, string Session, string? Issue, string? Pr, string? Card);
