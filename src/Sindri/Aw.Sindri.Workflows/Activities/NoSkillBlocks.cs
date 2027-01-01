using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The skill blocks of a build that loads none: 'run_skill' then finds no block, and the validator says so.</summary>
internal sealed class NoSkillBlocks : ISkillBlocks
{
    public static NoSkillBlocks Instance { get; } = new();

    public string Folder => string.Empty;

    public IReadOnlyList<LoadedSkillBlock> Loaded => [];

    public IReadOnlyList<SkippedSkillBlock> Skipped => [];

    public SkillBlocks LoadFolder(string folder) => new([], []);
}
