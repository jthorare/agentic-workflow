namespace Aw.Sindri.Features.SkillPush;

/// <summary>The scope presented to the owner. Revocation covers all revisions of the node.</summary>
internal sealed record SkillPushResponse(string Action, string Node, string Repo, string Skill, int Revision, string SpecHash, string FolderSha, string Digest);
