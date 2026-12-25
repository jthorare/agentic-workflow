namespace Aw.Sindri.Core.Missions;

/// <summary>The base branch turned red after a merge of Sindri, so nothing starts or merges in the repo.</summary>
/// <param name="Pull">The merged pull request ('owner/name#42').</param>
/// <param name="Check">The required check that fails.</param>
public sealed record MissionRedMain(string Pull, string Check);
