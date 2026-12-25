using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Read-only live fetch of one Linear project milestone and its issues (issue 6110).</summary>
internal sealed record GetLinearMilestoneRequest(string Milestone) : IQuery<LinearMilestoneResponse>;
