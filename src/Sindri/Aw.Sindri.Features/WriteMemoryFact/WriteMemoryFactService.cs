using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WriteMemoryFact;

/// <summary>
/// Writes a fact. The text is checked (SND-MEM-003), scrubbed and then embedded (a missing model stores the fact with no vector). A fact whose vector is at or above
/// <see cref="MemoryDedupe.Threshold"/> of an unexpired fact with the same tags refreshes that fact (action 'refreshed', one row); otherwise it is added.
/// </summary>
/// <param name="store">The memories.</param>
/// <param name="embedder">Embeds the scrubbed text.</param>
/// <param name="scrubber">Redacts the text before anything stores it.</param>
/// <param name="time">The clock.</param>
/// <param name="ids">The id source for a new fact's key.</param>
/// <param name="callers">Who is writing; the fact records the caller's actor as its writer (#2460).</param>
/// <param name="views">The views reader used to check whether a memory is configured on a board column rule.</param>
internal sealed class WriteMemoryFactService(
    IMemoryStore store,
    IMemoryEmbedder embedder,
    ITextScrubber scrubber,
    TimeProvider time,
    IIdGenerator ids,
    ICallerContextAccessor callers,
    IViewReader views) : IService<WriteMemoryFactRequest, WriteMemoryFactResponse>
{
    private readonly IMemoryStore _store = store;
    private readonly IMemoryEmbedder _embedder = embedder;
    private readonly ITextScrubber _scrubber = scrubber;
    private readonly TimeProvider _time = time;
    private readonly IIdGenerator _ids = ids;
    private readonly ICallerContextAccessor _callers = callers;
    private readonly IViewReader _views = views;

    public async ValueTask<Result<WriteMemoryFactResponse>> Handle(WriteMemoryFactRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var checkedText = MemoryFact.CheckText(request.Text);
        if (checkedText.IsError)
        {
            return checkedText.Error;
        }

        var name = await AllowedName(request.Name, cancellationToken).ConfigureAwait(false);
        if (name.IsError)
        {
            return name.Error;
        }

        var text = _scrubber.Scrub(checkedText.Value);
        var tags = Tags(request.Tags);
        var now = _time.GetUtcNow();
        if (request.ExpiresAt is { } expiry && expiry <= now)
        {
            return SindriErrors.MemoryExpiryPast.With("A fact's expiry has to be in the future.");
        }

        var embedded = await _embedder.Embed([text], cancellationToken).ConfigureAwait(false);
        var vector = embedded.Vectors is { Count: 1 } vectors ? vectors[0] : ReadOnlyMemory<float>.Empty;
        var key = "mf_" + _ids.NewId().ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        var fact = new MemoryFact(key, name.Value, text, tags, Origin(request.Provenance), request.ExpiresAt, now, now, vector, vector.IsEmpty ? null : embedded.Model, Writer);   // why: the writer is the caller, never the request
        // the dedupe decision and the write are one store transaction, so two near-same writes at once add one fact
        var written = await _store.AddOrRefresh(fact, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new WriteMemoryFactResponse(written.Value.Key, written.Value.Refreshed ? "refreshed" : "added");
    }

    // A request names where a fact came from (workflow, run, item, session) and nothing else: scope, trust level, provider, source path and content hash are set by an importer inside Sindri, never by a caller, so a session can't mint an OwnerAuthored fact.
    private static MemoryProvenance Origin(MemoryProvenance? requested) =>
        requested is null ? MemoryProvenance.None : new MemoryProvenance(requested.Workflow, requested.Run, requested.Item, requested.Session);

    // the name must parse, a reserved memory refuses services, and empirical-research / column-bound memories allow only the owner or a workflow
    private async ValueTask<Result<MemoryName>> AllowedName(string text, CancellationToken cancellationToken)
    {
        var name = MemoryName.Parse(text);
        if (name.IsError)
        {
            return name;
        }

        var refused = await ColumnMemoryPolicy.Refusal(_callers, name.Value, _views, cancellationToken).ConfigureAwait(false);
        return refused is not null ? refused : name;
    }

    private string Writer => _callers.Current?.Actor ?? "service:host";

    // Tags are lowercase, trimmed, sorted and without repeats, so the same set is the same identity.
    private string[] Tags(IReadOnlyList<string>? tags) =>
        tags is null ? [] : [.. tags.Select(t => _scrubber.Scrub(t).Trim().ToLowerInvariant()).Where(static t => t.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
}
