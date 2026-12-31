namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Indexed files of a repo that look like a role (<c>RoleLikePaths</c>) but match no glob the profile configures.</summary>
/// <param name="Count">How many.</param>
/// <param name="Examples">Up to <c>RoleLikePaths.ExampleLimit</c> of their paths, in path order.</param>
public sealed record UnassignedRoleFiles(int Count, IReadOnlyList<string> Examples);
