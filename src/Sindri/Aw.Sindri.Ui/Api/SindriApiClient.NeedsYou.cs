using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

/// <summary>The P4 routes (<see cref="SindriApiClient"/>, continued): what needs the human, the decisions, the requests, Decide and FileRequest.</summary>
internal sealed partial class SindriApiClient
{
    // The last needs-you list and the tag Sindri served with it (#2789): sent back as If-None-Match, so an unchanged list costs a 304.
    private Held? _needsYou;

    private sealed record Held(Uri Api, string Tag, NeedsYouList List);

    /// <summary>Forgets the kept list, so that the next read gets a whole answer, with how far the views are now.</summary>
    internal void ForgetNeedsYou() => _needsYou = null;

    private Held? HeldFor(Uri api) => _needsYou is { } last && last.Api == api ? last : null;

    /// <inheritdoc />
    public Task<Result<NeedsYouList>> NeedsYou(Uri api, CancellationToken cancellationToken) =>
        Get<NeedsYouList>(api, NeedsYouRoutes.NeedsYou, cancellationToken, view: true);

    /// <inheritdoc />
    public async Task<Result<NeedsYouList>> NeedsYouIfChanged(Uri api, CancellationToken cancellationToken)
    {
        var held = HeldFor(api);
        var tagged = new Tagged(held?.Tag);
        var read = await Call<NeedsYouList>(api, HttpMethod.Get, NeedsYouRoutes.NeedsYou, cancellationToken, new CallOptions(View: true, Tagged: tagged)).ConfigureAwait(false);
        if (tagged.Unchanged && held is not null)
        {
            // why: a 304 has no body, so the list's own cursor is an older answer's. The views had reached what the call asked for, or they would not have
            // answered: a reader that waits for an event would otherwise never see it reached.
            if (tagged.Reached > held.List.AsOf.Cursor)
            {
                _needsYou = held = held with { List = held.List with { AsOf = held.List.AsOf with { Cursor = tagged.Reached } } };
            }

            return held.List;
        }

        if (read.IsSuccess)
        {
            _needsYou = tagged.Served is { } tag ? new Held(api, tag, read.Value) : null;
        }

        return read;
    }

    /// <inheritdoc />
    public Task<Result<DecisionList>> Decisions(Uri api, bool? pending, string? item, CancellationToken cancellationToken) =>
        Get<DecisionList>(api, NeedsYouRoutes.Decisions(pending, item), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<RequestList>> Requests(Uri api, string? state, string? item, CancellationToken cancellationToken) =>
        Get<RequestList>(api, NeedsYouRoutes.RequestList(state, item), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<CommandAcceptedView>> Decide(Uri api, string decisionId, DecideRequest request, CancellationToken cancellationToken) =>
        Call<CommandAcceptedView>(api, HttpMethod.Post, NeedsYouRoutes.Decide(decisionId), cancellationToken, new CallOptions(Content: Payload.From(request,
            Json)));

    /// <inheritdoc />
    public Task<Result<RequestFiledView>> FileRequest(Uri api, FileRequestRequest request, CancellationToken cancellationToken) =>
        Call<RequestFiledView>(api, HttpMethod.Post, NeedsYouRoutes.Requests, cancellationToken, new CallOptions(Content: Payload.From(request, Json)));
}
