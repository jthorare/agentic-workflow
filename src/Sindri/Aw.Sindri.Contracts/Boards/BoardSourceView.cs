namespace Aw.Sindri.Contracts.Boards;

/// <summary>The GitHub source behind a board's open-PR radar.</summary>
/// <param name="Source">The source's name.</param>
/// <param name="Usable">False when its PRs can't be trusted (never synced, or failing).</param>
/// <param name="LastSync">When it last synced; null when it never did.</param>
/// <param name="LastCode">The code of its last failure, or null.</param>
public sealed record BoardSourceView(string Source, bool Usable, DateTimeOffset? LastSync = null, string? LastCode = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardSourceView(hidden)";
}
