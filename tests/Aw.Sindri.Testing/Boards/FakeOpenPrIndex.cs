using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// In-memory fake for <see cref="IOpenPrIndex"/>: stores closed/merged PRs normalized through <see cref="BoardPr"/>, filters results to the requested PRs (matching <c language="text">ContextOpenPrIndex</c>), and supports untrusted (null) and failing states.
/// </summary>
public sealed class FakeOpenPrIndex : IOpenPrIndex
{
    private Dictionary<string, ClosedPull>? _stored = new(StringComparer.Ordinal);
    private Error? _error;

    /// <summary>Gets how many times <see cref="Closed"/> was called.</summary>
    public int Reads { get; private set; }

    /// <summary>Gets the PR list from the most recent <see cref="Closed"/> call.</summary>
    public IReadOnlyList<string> Asked { get; private set; } = [];

    /// <summary>Configures the trusted stored closed/merged PRs, replacing any previous state.</summary>
    /// <param name="closed">Each closed PR ('owner/name#n') and whether it merged.</param>
    /// <returns>This fake.</returns>
    public FakeOpenPrIndex Answer(params (string Pr, bool Merged)[] closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        return AnswerPulls([.. closed.Select(static c => (c.Pr, new ClosedPull(c.Merged)))]);
    }

    /// <summary>Configures the trusted stored closed/merged PRs with head commit shas, replacing any previous state.</summary>
    /// <param name="closed">Each closed PR ('owner/name#n') and its stored closed/merged facts.</param>
    /// <returns>This fake.</returns>
    public FakeOpenPrIndex AnswerPulls(params (string Pr, ClosedPull Pull)[] closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        _error = null;
        _stored = new Dictionary<string, ClosedPull>(StringComparer.Ordinal);
        foreach (var (pr, pull) in closed)
        {
            if (BoardPr.TryParse(pr, out var repo, out var number))
            {
                _stored[BoardPr.Format(repo, number)] = pull.Merged ? pull : pull with { HeadSha = null };
            }
        }

        return this;
    }

    /// <summary>Marks the GitHub source as untrusted so <see cref="Closed"/> answers success with null.</summary>
    /// <returns>This fake.</returns>
    public FakeOpenPrIndex Untrusted()
    {
        _error = null;
        _stored = null;
        return this;
    }

    /// <summary>Makes <see cref="Closed"/> return <paramref name="error"/>.</summary>
    /// <param name="error">The error to return.</param>
    /// <returns>This fake.</returns>
    public FakeOpenPrIndex Fail(Error error)
    {
        _error = error;
        return this;
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prs);
        Reads++;
        Asked = prs;
        if (_error is { } error)
        {
            return ValueTask.FromResult<Result<IReadOnlyDictionary<string, ClosedPull>?>>(error);
        }

        if (_stored is null)
        {
            return ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null));
        }

        var matched = new Dictionary<string, ClosedPull>(StringComparer.Ordinal);
        foreach (var pr in prs)
        {
            if (BoardPr.TryParse(pr, out var repo, out var number))
            {
                var key = BoardPr.Format(repo, number);
                if (_stored.TryGetValue(key, out var pull))
                {
                    matched[key] = pull;
                }
            }
        }

        return ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(matched));
    }
}
