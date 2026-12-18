using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Act on a decision row (POST /sindri/home/rows/{id}/act, issue 5251).</summary>
/// <param name="Id">The decision's row.</param>
/// <param name="Action">'accept', 'choose', 'clarify' or 'defer'.</param>
/// <param name="Expect">The versions the person saw.</param>
/// <param name="Choice">For 'choose': one of the options.</param>
/// <param name="Text">For 'choose' on a question without options: the answer. For 'clarify': what they want to know.</param>
/// <param name="Until">For 'defer': when the decision comes back.</param>
internal sealed record ActOnDecisionRequest(HomeRowId Id, string? Action, DecisionExpect? Expect, string? Choice = null, string? Text = null, DateTimeOffset? Until = null) : ICommand<ActOnDecisionResponse>;
