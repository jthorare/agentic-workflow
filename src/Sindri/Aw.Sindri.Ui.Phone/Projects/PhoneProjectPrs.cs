namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>The open PRs of a project that wait on the same thing.</summary>
/// <param name="Heading">What they wait on.</param>
/// <param name="Prs">The PRs.</param>
internal sealed record PhoneProjectPrs(string Heading, IReadOnlyList<PhoneProjectPr> Prs);
