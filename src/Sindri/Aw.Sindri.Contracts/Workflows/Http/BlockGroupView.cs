namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One group of the picker.</summary>
/// <param name="Group">The group's name.</param>
/// <param name="Blocks">Its blocks, by title.</param>
public sealed record BlockGroupView(string Group, IReadOnlyList<BlockView> Blocks);
