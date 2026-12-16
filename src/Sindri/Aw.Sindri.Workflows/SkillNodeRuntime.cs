namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>What a 'run_skill' node's activities use (#4915): the launch and the result watch.</summary>
/// <param name="Launching">Launches the session.</param>
/// <param name="Watching">Watches it and reads its result file.</param>
internal sealed record SkillNodeRuntime(SkillNodeLaunching Launching, SkillNodeWatching Watching);
