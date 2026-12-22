using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearAssignments"/> over the read client: queries only, never the store, no team or project filter. Closed states are filtered by Linear and checked again here.
/// The read is bounded (<see cref="MaxPages"/>, <see cref="MaxRows"/>, <see cref="_totalDeadline"/>) and complete or an error, so a caller may read a missing issue as no longer assigned.
/// </summary>
/// <param name="linear">The factory of Linear's parts.</param>
internal sealed class LinearAssignments(LinearSources linear) : ILinearAssignments
{
    private const int PageSize = 50;
    private const int MaxPages = 100;
    private const int MaxRows = 5000;
    private static readonly TimeSpan _totalDeadline = TimeSpan.FromSeconds(30);
    private static readonly string[] _closed = ["completed", "canceled", "duplicate"];

    /// <inheritdoc />
    public async ValueTask<Result<LinearAssignmentSet>> Open(LinearSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(_totalDeadline);
        try
        {
            return await ReadAll(linear.CreateClient(settings), total.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Incomplete("it ran out of time");
        }
    }

    private static Error Incomplete(string why) => ContextErrors.LinearUnexpectedReply.With($"the read of your assigned issues is incomplete ({why}); nothing changed, sync again");

    private async ValueTask<Result<LinearAssignmentSet>> ReadAll(LinearClient client, CancellationToken cancellationToken)
    {
        var scan = new Scan();
        for (var page = 0; page < MaxPages && !scan.Done; page++)
        {
            var read = await client.Query<LinearAssignedData>("AssignedIssues", Variables(scan.After), linear.Deadline(), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (scan.Take(read.Value) is { } why)
            {
                return Incomplete(why);
            }
        }

        return scan.Done ? scan.Set() : Incomplete("more than 100 pages");
    }

    // what the pages read so far hold; Take says why the read can't be trusted, or null
    private sealed class Scan
    {
        private readonly Dictionary<string, LinearAssignedNode> _issues = new(StringComparer.Ordinal);
        private readonly HashSet<string> _cursors = new(StringComparer.Ordinal);
        private (string Workspace, string Viewer, string Key)? _who;
        private int _rows;

        internal string? After { get; private set; }

        internal bool Done { get; private set; }

        internal string? Take(LinearAssignedData data)
        {
            var (organization, viewer) = data;
            if (Account((organization.Id, viewer.Id, organization.UrlKey)) is { } account)
            {
                return account;
            }

            _rows += viewer.AssignedIssues.Nodes.Count;
            if (_rows > MaxRows)
            {
                return "more than 5000 issues";
            }

            return Keep(viewer.AssignedIssues.Nodes) ?? Next(viewer.AssignedIssues.PageInfo);
        }

        private string? Account((string Workspace, string Viewer, string Key) now)
        {
            if (!ExternalId.TryFrom(now.Workspace, out _) || !ExternalId.TryFrom(now.Viewer, out _))
            {
                return "the account has no usable id";
            }

            if (_who is { } first && first != now)
            {
                return "the signed-in account changed between pages";
            }

            _who = now;
            return null;
        }

        private string? Keep(IEnumerable<LinearAssignedNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (!Guid.TryParse(node.Id, out _) || node.State?.Type is null)
                {
                    return "an issue has no usable id or state";
                }

                if (!_issues.TryGetValue(node.Id, out var held) || node.UpdatedAt > held.UpdatedAt)
                {
                    _issues[node.Id] = node;
                }
            }

            return null;
        }

        internal LinearAssignmentSet Set()
        {
            var issues = new List<LinearAssignedIssue>(_issues.Count);
            foreach (var node in _issues.Values)
            {
                if (node.State is { Type: { } type } state && !_closed.Contains(type, StringComparer.OrdinalIgnoreCase))
                {
                    issues.Add(new LinearAssignedIssue(ExternalId.From(node.Id), string.IsNullOrWhiteSpace(node.Identifier) ? node.Id : node.Identifier, node.Title ?? string.Empty, state.Name, type));
                }
            }

            // why: Set is only called once a page was taken, so the account is known
            var (workspace, viewerId, key) = _who!.Value;
            return new LinearAssignmentSet(ExternalId.From(workspace), ExternalId.From(viewerId), key, issues);
        }

        private string? Next(LinearPageInfo info)
        {
            if (!info.HasNextPage)
            {
                Done = true;
                return null;
            }

            if (info.EndCursor is not { Length: > 0 } next || !_cursors.Add(next))
            {
                return "Linear repeated or omitted a page cursor";
            }

            After = next;
            return null;
        }
    }

    private static JsonObject Variables(string? after)
    {
        var variables = new JsonObject
        {
            ["first"] = PageSize,
            ["filter"] = new JsonObject { ["state"] = new JsonObject { ["type"] = new JsonObject { ["nin"] = new JsonArray([.. _closed.Select(static t => (JsonNode)t)]) } } },
        };
        if (after is not null)
        {
            variables["after"] = after;
        }

        return variables;
    }
}
