namespace Aw.Sindri.Features.Boards;

/// <summary>What the base branch says about a red pull request.</summary>
/// <param name="FailsToo">Whether it fails every failed check of the head; null when it could not be read.</param>
/// <param name="Commit">The commit of the base branch that says so.</param>
internal readonly record struct BaseRed(bool? FailsToo, string? Commit);
