using Aw.Sindri.Features.HomeDecisions;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of an act on a decision (issue 5251). Every field defaults to null, so a missing one is refused by the service with its own reason.</summary>
/// <param name="Action">'accept', 'choose', 'clarify' or 'defer'.</param>
/// <param name="Expect">'ask.expect' of the row as it was read.</param>
/// <param name="Choice">For 'choose': one of the options.</param>
/// <param name="Text">For 'choose' on a question without options, or 'clarify': the text.</param>
/// <param name="Until">For 'defer': when the decision comes back.</param>
/// <param name="Note">Refused when not blank: a decision keeps no note.</param>
internal sealed record ActOnDecisionBody(string? Action = null, DecisionExpect? Expect = null, string? Choice = null, string? Text = null, DateTimeOffset? Until = null, string? Note = null);
