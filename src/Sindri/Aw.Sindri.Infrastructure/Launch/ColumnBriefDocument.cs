namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The file beside a launch that the prompt hook reads (docs/teams/linux/seams.md, "The brief of a column").</summary>
/// <param name="Prompt">The text the brief belongs to, exactly.</param>
/// <param name="Context">What the hook prints.</param>
internal sealed record ColumnBriefDocument(string Prompt, string Context);
