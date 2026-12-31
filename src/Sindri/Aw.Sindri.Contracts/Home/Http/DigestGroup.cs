namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The lines of one project (issue 5255).</summary>
/// <param name="Project">The project, as the decision's source names it, or null for the lines no source gives a project.</param>
/// <param name="Decisions">What still waits for the owner's answer, the new ones first.</param>
/// <param name="Failures">What is failed and not seen or fixed yet, the new ones first.</param>
/// <param name="Recoveries">What failed and works again.</param>
public sealed record DigestGroup(
    string? Project,
    IReadOnlyList<DigestEntry> Decisions,
    IReadOnlyList<DigestEntry> Failures,
    IReadOnlyList<DigestEntry> Recoveries);
