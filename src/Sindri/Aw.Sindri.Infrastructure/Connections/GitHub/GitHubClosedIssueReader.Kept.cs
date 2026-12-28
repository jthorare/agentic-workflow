using System.Runtime.InteropServices;
using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Connections.GitHub;

/// <summary>The kept answers of the issue reads (#7044), in memory only.</summary>
internal sealed partial class GitHubClosedIssueReader
{
    private const long MaxKeptBytes = 8L * 1024 * 1024;
    private const long MaxKeptAnswerBytes = 1024 * 1024;

    private readonly KeptAnswers<JsonElement> _kept = new(MaxKeptBytes, MaxKeptAnswerBytes);

    private static async Task<JsonElement> Parse(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return doc.RootElement.Clone();
        }
    }

    private void Remember(string token, string? address, HttpResponseMessage response, JsonElement answer)
    {
        if (address is not null && response.Headers.ETag is { } tag)
        {
            _kept.Keep(token, address, new KeptAnswer<JsonElement>(tag.ToString(), answer, 2L * JsonMarshal.GetRawUtf8Value(answer).Length));   // why: a parsed document holds its text and an index of about the same size
        }
    }
}
