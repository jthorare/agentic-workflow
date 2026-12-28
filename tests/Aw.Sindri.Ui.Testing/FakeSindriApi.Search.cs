using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;

namespace Aw.Sindri.Ui.Testing;

/// <summary>GET /sindri/search of the fake (issue 6088): what each query finds, set by the test; nothing for any other.</summary>
internal sealed partial class FakeSindriApi
{
    private int _searches;

    /// <summary>What a query finds, by its text as the app sends it (lower case, no spaces).</summary>
    public Dictionary<string, SearchAnswer> Found { get; } = new(StringComparer.Ordinal);

    /// <summary>When set, a search waits on it before answering.</summary>
    public TaskCompletionSource? SearchGate { get; set; }

    /// <summary>True makes every search fail.</summary>
    public bool SearchFails { get; set; }

    /// <summary>How many searches have answered.</summary>
    public int SearchesAnswered => Volatile.Read(ref _searches);

    public async Task<Result<SearchAnswer>> Search(Uri api, string query, CancellationToken cancellationToken)
    {
        await WaitFor(SearchGate, cancellationToken).ConfigureAwait(false);
        _ = Interlocked.Increment(ref _searches);
        if (SearchFails)
        {
            return Unreachable<SearchAnswer>(api);
        }

        return Found.TryGetValue(query, out var found) ? found : new SearchAnswer([], [], []);
    }
}
