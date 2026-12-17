namespace Aw.Sindri.Core.Evolve;

/// <summary>One finding's outcome as the correction miner reads it: a title and opaque refs, never turn text or the finding's body.</summary>
/// <param name="Sequence">Its place in the local outcome log; the cursor moves past it only after its proposals are saved.</param>
/// <param name="At">Where it was seen.</param>
/// <param name="Disposition">What happened to it.</param>
/// <param name="LineageKey">The local lineage of the work it came from (issue, PR chain and sessions grouped); outcomes that share it are not independent.</param>
/// <param name="Target">What the correction would change: 'skill:&lt;name&gt;', 'rule:&lt;id&gt;' or 'doc:&lt;path&gt;'.</param>
/// <param name="Title">The correction in general words, as the proposal store already keeps titles; the log stores its <see cref="ProposalTitles.Normalized"/> form.</param>
/// <param name="Provider">The agent provider the reviewed work came from.</param>
/// <param name="SourceRef">The opaque ref of the session turn behind it, as 'transcript:&lt;id&gt;#&lt;turn&gt;'.</param>
internal sealed record CorrectionOutcome(
    long Sequence,
    CorrectionObservation At,
    CorrectionDisposition Disposition,
    string LineageKey,
    string Target,
    string Title,
    string Provider,
    string SourceRef);
