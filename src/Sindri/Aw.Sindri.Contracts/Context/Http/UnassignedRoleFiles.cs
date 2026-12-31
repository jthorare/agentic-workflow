namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Indexed files of a repo that look like a role (‘RoleLikePaths’) but match no glob the profile configures.</summary>
/// <param name="Count">How many.</param>
/// <param name="Examples">Up to ‘RoleLikePaths.ExampleLimit’ of their paths, in path order.</param>
public sealed record UnassignedRoleFiles(int Count, IReadOnlyList<string> Examples);
