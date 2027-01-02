using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetHomeRank;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Features.ListHome;
using Aw.Sindri.Features.ListHomeDone;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Home reads (home spec §8): GET /sindri/home?split=&amp;after=&amp;limit=&amp;snoozed=&amp;project=&amp;repo=&amp;urgency=&amp;channel= (project, repo and urgency narrow the page, issue 5250; channel is owner (the default), minion or all), GET /sindri/home/rows/{id} and GET /sindri/home/rank/{id} (the ids percent-encoded), and GET /sindri/home/done. Each binds, calls one service and maps the result.
/// The one write is the act on a decision (issue 5251); snooze, done, undo and mute of any row are later phases.
/// </summary>
internal static class HomeEndpoints
{
    internal static RouteGroupBuilder MapHomeReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/home", static async Task<IResult> (string? split, string? after, int? limit, string? snoozed, string? project, string? repo, string? urgency, string? channel, string? fence, IService<ListHomeRequest, ListHomeResponse> service, ICallerContextAccessor callers, IHomeFencing fencing, CancellationToken ct) =>
        {
            var request = ListRequest(new HomeListQuery(split, after, limit, snoozed, new HomeFilterQuery(project, repo, urgency), channel));
            if (request.IsError)
            {
                return request.ToHttpResult();
            }

            var page = await service.Handle(request.Value, ct).ConfigureAwait(false);
            return FencePage(page, fence, callers) ? fencing.Rows(page.Value) : page.ToHttpResult();
        })
            .WithContract<Contracts.HomeView>();
        _ = group.MapGet("/home/rows/{id}", static async Task<IResult> (string id, string? fence, IService<GetHomeRowRequest, GetHomeRowResponse> service, ICallerContextAccessor callers, IHomeFencing fencing, CancellationToken ct) =>
        {
            var rowId = RowId(id);
            if (rowId.IsError)
            {
                return rowId.ToHttpResult();
            }

            var read = await service.Handle(new GetHomeRowRequest(rowId.Value), ct).ConfigureAwait(false);
            return ShouldFence(read, callers, fence) ? fencing.Decision(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.HomeRowOne>();
        _ = group.MapGet("/home/done", static async Task<IResult> (IService<ListHomeDoneRequest, ListHomeDoneResponse> service, CancellationToken ct) =>
            (await service.Handle(new ListHomeDoneRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/home/rank/{id}", static async Task<IResult> (string id, IService<GetHomeRankRequest, GetHomeRankResponse> service, CancellationToken ct) =>
        {
            var rowId = RowId(id);
            return rowId.IsError ? rowId.ToHttpResult() : (await service.Handle(new GetHomeRankRequest(rowId.Value), ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }

    /// <summary>POST /sindri/home/rows/{id}/act (home spec §8, issue 5251): the owner settles a decision. It binds, calls one service and maps the result.</summary>
    internal static RouteGroupBuilder MapHomeWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/home/rows/{id}/act", static async Task<IResult> (string id, ActOnDecisionBody? body, IService<ActOnDecisionRequest, ActOnDecisionResponse> service, CancellationToken ct) =>
        {
            var rowId = RowId(id);
            if (rowId.IsError)
            {
                return rowId.ToHttpResult();
            }

            if (!string.IsNullOrWhiteSpace(body?.Note))
            {
                return ((Result<ActOnDecisionResponse>)SindriErrors.InvalidInput.With("a decision takes no 'note'; nothing was sent (fix: answer the run's question with 'sindri answer <run>/<node> --note')")).ToHttpResult();
            }

            return (await service.Handle(new ActOnDecisionRequest(rowId.Value, body?.Action, body?.Expect, body?.Choice, body?.Text, body?.Until), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Home.DecisionActBody, Contracts.Home.DecisionActedView>();
        return group;
    }

    // The page, fenced for a session and for any caller that asks (fence=1): a lane's question and an alert's words came from another program.
    // why: the ToHttpResult call stays in the endpoint lambda: a named method here would make Endpoints depend on the Host root (ARCH-CYCLE-001)
    private static bool FencePage(Result<ListHomeResponse> page, string? fence, ICallerContextAccessor callers) =>
        !page.IsError && TodoEndpoints.Fenced(callers, fence);

    private static Result<ListHomeRequest> ListRequest(HomeListQuery query)
    {
        var which = Split(query.Split);
        var queue = Channel(query.Channel);
        var filter = Filter(query.Filter.Project, query.Filter.Repo, query.Filter.Urgency);
        if (which.IsError || queue.IsError || filter.IsError)
        {
            return which.IsError ? which.Error : queue.IsError ? queue.Error : filter.Error;
        }

        var snoozed = string.Equals(query.Snoozed, "1", StringComparison.Ordinal) || string.Equals(query.Snoozed, "true", StringComparison.Ordinal);
        return new ListHomeRequest(which.Value, snoozed, string.IsNullOrEmpty(query.After) ? null : query.After, query.Limit ?? 0, filter.Value, queue.Value);
    }

    private sealed record HomeFilterQuery(string? Project, string? Repo, string? Urgency);

    private sealed record HomeListQuery(string? Split, string? After, int? Limit, string? Snoozed, HomeFilterQuery Filter, string? Channel);

    private static bool ShouldFence(Result<GetHomeRowResponse> read, ICallerContextAccessor callers, string? fence) =>
        !read.IsError && read.Value.Ask is not null && (callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence));

    // why: ASP.NET keeps an escaped '/' as "%2F" in a route value (ProjectRoute.Segment has the same rule), and a gh: row id holds one, so the segment is unescaped here, once, for both routes
    private static Result<HomeRowId> RowId(string id) => HomeRowId.TryFrom(Uri.UnescapeDataString(id), out var rowId)
        ? rowId
        : SindriErrors.InvalidInput.With($"'{SafeText.Line(SafeText.Escape(id), 80)}' isn't a Home row id (<source>:<id>, such as gh:pr:owner/repo#12)");

    // The page's filter (issue 5250): each of project, repo and urgency is optional, and an empty value is no filter.
    private static Result<HomeFilter?> Filter(string? project, string? repo, string? urgency)
    {
        RepoName? named = null;
        if (!string.IsNullOrEmpty(repo))
        {
            if (!RepoName.TryFrom(repo, out var parsed))
            {
                return SindriErrors.InvalidInput.With($"'{SafeText.Line(SafeText.Escape(repo), 80)}' isn't a repo name (fix: ?repo=<a repo of the profile>)");
            }

            named = parsed;
        }

        var level = Urgency(urgency);
        if (level.IsError)
        {
            return level.Error;
        }

        var filter = new HomeFilter(string.IsNullOrEmpty(project) ? null : project, named, level.Value);
        return filter.IsEmpty ? null : filter;
    }

    private static Result<HomeUrgency?> Urgency(string? urgency) => urgency switch
    {
        null or "" => (HomeUrgency?)null,
        "blocking" => (HomeUrgency?)HomeUrgency.Blocking,
        "waiting" => (HomeUrgency?)HomeUrgency.Waiting,
        "later" => (HomeUrgency?)HomeUrgency.Later,
        _ => SindriErrors.InvalidInput.With($"urgency is blocking, waiting or later, not '{SafeText.Line(SafeText.Escape(urgency), 40)}' (fix: ?urgency=blocking)"),
    };

    // The queue to read: the owner's when none is named, so routine agent coordination never shows in a read that does not ask for it.
    private static Result<HomeChannel?> Channel(string? channel) => channel switch
    {
        null or "" or "owner" => (HomeChannel?)HomeChannel.Owner,
        "minion" => (HomeChannel?)HomeChannel.Minion,
        "all" => (HomeChannel?)null,
        _ => SindriErrors.InvalidInput.With($"channel is owner, minion or all, not '{SafeText.Line(SafeText.Escape(channel), 40)}' (fix: ?channel=minion)"),
    };

    private static Result<HomeGroup?> Split(string? split) => split switch
    {
        null or "" => (HomeGroup?)null,
        "needs-you" => HomeGroup.NeedsYou,
        "moving" => HomeGroup.Moving,
        _ => SindriErrors.InvalidInput.With($"split is needs-you or moving, not '{SafeText.Line(SafeText.Escape(split), 40)}' (fix: ?split=needs-you)"),
    };
}
