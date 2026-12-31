namespace Aw.Sindri.Contracts.Reviews;

/// <summary>A Linear issue chip: its key and the sindri://linear/KEY link (plain text until the Linear sheet exists).</summary>
public sealed record ReviewIssueView(string Key, string Href)
{
    /// <inheritdoc />
    public override string ToString() => "ReviewIssueView(hidden)";
}
