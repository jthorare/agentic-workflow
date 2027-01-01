namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What a 'run_skill' node's activities use (#4915): the launch, the result watch and the publication check.</summary>
/// <param name="Launching">Launches the session.</param>
/// <param name="Watching">Watches it and reads its result file.</param>
/// <param name="Publication">Reads whether a fix reached its PR.</param>
internal sealed record SkillNodeRuntime(SkillNodeLaunching Launching, SkillNodeWatching Watching, SkillPublicationWatching Publication);
