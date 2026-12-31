using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>What a create asks for: the repo, the folder and its id, who asks, and whether an idle tree may be re-pointed in place of a new one.</summary>
/// <param name="Repo">The profile's repo name.</param>
/// <param name="Path">The folder.</param>
/// <param name="Ref">The folder's id.</param>
/// <param name="Caller">Who asks.</param>
/// <param name="Reuse">True for reuse-clean.</param>
public sealed record Ask(string Repo, string Path, string Ref, CallerContext Caller, bool Reuse);
