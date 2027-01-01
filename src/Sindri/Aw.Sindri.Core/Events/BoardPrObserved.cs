namespace Aw.Sindri.Core.Events;

/// <summary>
/// The 'board.pr.observed' payload (issue 5730): one pull request change a poll saw. It holds identifiers and codes only, never provider text.
/// Key 'board.pr.observed:&lt;kind&gt;:&lt;repo&gt;#&lt;number&gt;:&lt;delivery&gt;', so an overlapping poll records it once.
/// </summary>
/// <param name="Repo">'owner/name', lowercase.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="Kind">'merged', 'review', 'checks' or 'conflict'.</param>
/// <param name="Delivery">The provider delivery's stable id.</param>
/// <param name="Outcome">The review state, the checks conclusion, 'merged' or 'conflicting'; 'other' for a word not known here.</param>
/// <param name="HeadSha">The observed head, absent on older events.</param>
public sealed record BoardPrObserved(string Repo, int Number, string Kind, string Delivery, string Outcome, string? HeadSha = null);
