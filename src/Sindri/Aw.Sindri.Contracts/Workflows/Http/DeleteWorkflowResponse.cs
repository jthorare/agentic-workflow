using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The workflow is archived and its resources are purged, as far as the purge got.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="ArchivedAt">When it was archived.</param>
/// <param name="RunsKept">How many runs the workflow has, test runs included; they stay readable.</param>
/// <param name="BytesFreed">The bytes the purged resources held (an unmeasured resource adds nothing).</param>
/// <param name="ResourcesStayed">The owners (<c lang="text">workflow:slug</c>, <c lang="text">node:slug/id</c>) whose purge failed, so their resources stay; empty when all went. An owner whose folder was moved aside and could not be put back is followed by a note in brackets saying where the folder is.</param>
public sealed record DeleteWorkflowResponse(WorkflowSlug Slug, DateTimeOffset ArchivedAt, int RunsKept, long BytesFreed, IReadOnlyList<string> ResourcesStayed);
