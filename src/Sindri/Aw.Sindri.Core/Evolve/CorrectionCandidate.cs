namespace Aw.Sindri.Core.Evolve;

/// <summary>One correction with the outcomes behind it, grouped by target and normalized title.</summary>
/// <param name="Target">What it would change.</param>
/// <param name="Title">The title of its earliest supporting outcome.</param>
/// <param name="Support">Distinct lineages with a confirmed fix.</param>
/// <param name="Contradicting">Distinct lineages where the owner accepted the tradeoff or the finding was a false positive.</param>
/// <param name="Route">Where it goes.</param>
/// <param name="SourceRefs">The opaque refs of its supporting outcomes, ordered and distinct.</param>
/// <param name="Providers">The providers its supporting outcomes came from, ordered and distinct.</param>
internal sealed record CorrectionCandidate(
    string Target,
    string Title,
    int Support,
    int Contradicting,
    CorrectionRoute Route,
    IReadOnlyList<string> SourceRefs,
    IReadOnlyList<string> Providers);
