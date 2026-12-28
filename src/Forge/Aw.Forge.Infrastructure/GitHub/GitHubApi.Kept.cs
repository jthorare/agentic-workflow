using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aw.Forge.Core;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The kept answers of the reads (#7044): GitHub counts no request it answers with a 304, so a read names the ETag of the answer it holds. Every read still asks GitHub. A write, a query, a streamed body, a strict read (the review readiness) and a fresh one (before a post) neither use nor keep an answer.</summary>
internal sealed partial class GitHubApi
{
    private const long MaxKeptBytes = 64L * 1024 * 1024;
    private const long MaxKeptAnswerBytes = 8L * 1024 * 1024;
    private const int DefaultPageSize = 30;

    private readonly KeptAnswers<GitHubReply> _kept = new(MaxKeptBytes, MaxKeptAnswerBytes);

    private readonly GitHubApi? _fresh = keeps ? new GitHubApi(http, credentials, hosts, keeps: false) : null;

    /// <summary>The same API for the reads that decide something at the moment of an act, such as a post: they neither use nor keep an answer.</summary>
    internal GitHubApi Fresh => _fresh ?? this;

    private bool MayKeep(Wire wire) => keeps && wire.Method == HttpMethod.Get && wire is { Sink: null, Strict: false };

    // why: the raw bytes of a file and its JSON have the same URL
    private static string Address(Wire wire) => (wire.Raw ? "raw " : "json ") + wire.Url.AbsoluteUri;

    // Names the kept answer's ETag in the request.
    private KeptAnswer<GitHubReply>? AskWhetherKept(HttpRequestMessage request, Wire wire, string token)
    {
        if (!MayKeep(wire) || _kept.Find(token, Address(wire)) is not { } kept)
        {
            return null;
        }

        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(kept.Tag));
        return kept;
    }

    // Keeps a good answer, and forgets the one before it when this one can't be kept or GitHub refused. An outage or a rate limit says nothing about the answer, so it stays.
    private void Remember(Wire wire, string token, HttpResponseMessage response, Result<GitHubReply> read)
    {
        if (!MayKeep(wire) || (int)response.StatusCode >= 500 || IsThrottled(read))
        {
            return;
        }

        if (read.IsSuccess && response.StatusCode == HttpStatusCode.OK && response.Headers.ETag is { } tag && SizeOf(read.Value) is { } bytes && !MayHideANextPage(read.Value, wire.Url))
        {
            _kept.Keep(token, Address(wire), new KeptAnswer<GitHubReply>(tag.ToString(), read.Value, bytes));
            return;
        }

        _kept.Drop(token, Address(wire));
    }

    private static bool IsThrottled(Result<GitHubReply> read) =>
        read.IsError ? read.Error.Code == ForgeErrors.RateLimited.Code : read.Value.Throttled;

    // About what the answer takes in memory; null for one that couldn't be read whole.
    // why: a parsed document holds its text and an index of about the same size
    private static long? SizeOf(GitHubReply reply) =>
        reply.BadNext || reply.Malformed ? null
        : reply.Raw is { } raw ? raw.Length
        : reply.Body.ValueKind == JsonValueKind.Undefined ? null
        : 2L * JsonMarshal.GetRawUtf8Value(reply.Body).Length;

    // why: the ETag is made from the body. When a full last page gets a page after it, only its Link header changes, and a 304 carries no Link header. A list inside an object is safe: its total count is in the body.
    private static bool MayHideANextPage(GitHubReply reply, Uri url) =>
        reply.Next is null && reply.Body.ValueKind == JsonValueKind.Array && reply.Body.GetArrayLength() >= PageSize(url);

    private static int PageSize(Uri url)
    {
        const string name = "per_page=";
        var asked = url.Query.TrimStart('?').Split('&').FirstOrDefault(static p => p.StartsWith(name, StringComparison.Ordinal));
        return asked is not null && int.TryParse(asked[name.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var size) ? size : DefaultPageSize;
    }
}
