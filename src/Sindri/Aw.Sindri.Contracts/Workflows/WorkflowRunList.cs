namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflows/{slug}/runs[?before=ID]: a page of a workflow's runs, newest first.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="Runs">The runs; none when it never ran.</param>
/// <param name="More">True when older runs exist past the ones served (the server serves at most 50 a page; the next page is asked for before the oldest run read).</param>
public sealed record WorkflowRunList(string Slug, IReadOnlyList<WorkflowRunRowView> Runs, bool More = false);
