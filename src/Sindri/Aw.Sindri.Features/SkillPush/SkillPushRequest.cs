using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.SkillPush;

/// <summary>An owner's preview, grant or revocation of a workflow node's push permission.</summary>
internal sealed record SkillPushRequest(WorkflowSlug Slug, string Node, string Action, string? Digest) : ICommand<SkillPushResponse>;
