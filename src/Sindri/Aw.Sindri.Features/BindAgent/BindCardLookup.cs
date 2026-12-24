using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>Inputs for resolving or auto-creating a board card during <see cref="BindAgentService"/>.</summary>
internal sealed record BindCardLookup(CallerContext Caller, SessionId Session, string IssueKey, string? PrimaryPr, string? ExplicitTitle);
