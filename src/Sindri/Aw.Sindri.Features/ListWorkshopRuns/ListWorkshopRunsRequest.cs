using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ListWorkshopRuns;

/// <summary>The runs since Sindri started: for each worktree the newest.</summary>
internal sealed record ListWorkshopRunsRequest : IQuery<ListWorkshopRunsResponse>;
