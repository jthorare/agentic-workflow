namespace Aw.Sindri.Core.HomeReads;

/// <summary>The versions behind a decision as it was read (issue 5251). An act sends them back unchanged, and Sindri refuses it when one moved.</summary>
/// <param name="Ask">The question's version: for a workflow question, the ledger sequence it was asked at.</param>
/// <param name="Evidence">A digest of what the person read: the decision, the observed behaviour, the options, the recommendation, the proof and the head commit.</param>
/// <param name="Card">The board card and its version ('&lt;card&gt;@v&lt;version&gt;'), or null when the decision has no card.</param>
public sealed record HomeAskExpect(string Ask, string Evidence, string? Card);
