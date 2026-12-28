namespace Aw.Sindri.Core.Events;

/// <summary>A column's new name (issue 6105). The column keeps its place, its cards and its rules.</summary>
/// <param name="From">The name it had, as the board held it.</param>
/// <param name="To">The new name.</param>
public sealed record BoardColumnRename(string From, string To)
{
    /// <summary><paramref name="column"/> after this rename.</summary>
    /// <param name="column">A column name, or none.</param>
    /// <returns><see cref="To"/> when it names the renamed column (case ignored), else <paramref name="column"/>.</returns>
    public string? Apply(string? column) => string.Equals(column, From, StringComparison.OrdinalIgnoreCase) ? To : column;
}
