using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Adapter exposing Linear's stored issue titles to <see cref="IIssueTitleLookup"/> without leaking the LinearIssues slice.</summary>
internal sealed class LinearIssueTitleLookup(ILinearIssueFacts facts) : IIssueTitleLookup
{
    /// <inheritdoc/>
    public async ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(issueKey) || issueKey.StartsWith("GH-", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var detail = await facts.Detail(issueKey, cancellationToken).ConfigureAwait(false);
        if (detail.IsError || detail.Value is not { Row: { Title.Length: > 0 } row })
        {
            return null;
        }

        var source = BoardCardIds.Linear(row.Record) ?? BoardCardIds.Local("issue:" + issueKey.ToUpperInvariant());
        return new IssueTitleMatch(row.Title.Trim(), source);
    }
}
