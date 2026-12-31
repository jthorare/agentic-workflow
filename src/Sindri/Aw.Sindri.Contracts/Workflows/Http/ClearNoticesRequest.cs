using ShownNotice = Aw.Sindri.Contracts.Notices.ShownNotice;
namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The owner clears the notes shown to them, all in one request (POST /sindri/needs-you/notices/clear). Questions and failures are never cleared this way (issue 5814).</summary>
/// <param name="Notices">The notes shown.</param>
public sealed record ClearNoticesRequest(IReadOnlyList<ShownNotice> Notices);
