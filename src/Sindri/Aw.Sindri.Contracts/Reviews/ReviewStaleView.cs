namespace Aw.Sindri.Contracts.Reviews;

/// <summary>The list's error line (review page spec §6.3), shown above the last rows.</summary>
/// <param name="Text">"PR list is from 23:45. GitHub didn't answer.".</param>
/// <param name="Code">The source's error code, for a details tooltip; null when none.</param>
public sealed record ReviewStaleView(string Text, string? Code = null)
{
    /// <inheritdoc />
    public override string ToString() => "ReviewStaleView(hidden)";
}
