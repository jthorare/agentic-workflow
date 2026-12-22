using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearAssignments"/> over the read client: queries only, never the store, no team or project filter. Closed states are filtered by Linear and checked again here.
/// The read is bounded (<see cref="MaxPages"/>, <see cref="MaxRows"/>, <see cref="TotalDeadline"/>) and complete or an error, so a caller may read a missing issue as no longer assigned.
/// </summary>
/// <param name="linear">The factory of Linear's parts.</param>
internal sealed class LinearAssignments(LinearSources linear) : ILinearAssignments
{
    private const int PageSize = 50;
    private const int MaxPages = 100;
    private const int MaxRows = 5000;
    private static readonly TimeSpan TotalDeadline = TimeSpan.FromSeconds(30);
    private static readonly string[] _closed = ["completed", "canceled", "duplicate"];

    /// <inheritdoc />
    public async ValueTask<Result<LinearAssignmentSet>> Open(LinearSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(TotalDeadline);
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
        var issues = new Dictionary<string, LinearAssignedNode>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        (string Workspace, string Viewer, string Key)? who = null;
        string? after = null;
        var rows = 0;
        for (var page = 0; page < MaxPages; page++)
        {
            var read = await client.Query<LinearAssignedData>("AssignedIssues", Variables(after), linear.Deadline(), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            var (organization, viewer) = read.Value;
            if (!ExternalId.TryFrom(organization.Id, out _) || !ExternalId.TryFrom(viewer.Id, out _))
            {
                return Incomplete("the account has no usable id");
            }

            var now = (organization.Id, viewer.Id, organization.UrlKey);
            if (who is { } first && first != now)
            {
                return Incomplete("the signed-in account changed between pages");
            }

            who = now;
            rows += viewer.AssignedIssues.Nodes.Count;
            if (rows > MaxRows)
            {
                return Incomplete("more than 5000 issues");
            }

            foreach (var node in viewer.AssignedIssues.Nodes)
            {
                if (!Guid.TryParse(node.Id, out _) || !ExternalId.TryFrom(node.Id, out _) || node.State?.Type is null)
                {
                    return Incomplete("an issue has no usable id or state");
                }

                if (!issues.TryGetValue(node.Id, out var held) || node.UpdatedAt > held.UpdatedAt)
                {
                    issues[node.Id] = node;
                }
            }

            var info = viewer.AssignedIssues.PageInfo;
            if (!info.HasNextPage)
            {
                return Set(who.Value, issues.Values);
            }

            if (info.EndCursor is not { Length: > 0 } next || !cursors.Add(next))
            {
                return Incomplete("Linear repeated or omitted a page cursor");
            }

            after = next;
        }

        return Incomplete("more than 100 pages");
    }

    private static LinearAssignmentSet Set((string Workspace, string Viewer, string Key) who, IEnumerable<LinearAssignedNode> nodes) => new(
        ExternalId.From(who.Workspace),
        ExternalId.From(who.Viewer),
        who.Key,
        [.. nodes
            .Where(static n => !_closed.Contains(n.State!.Type, StringComparer.OrdinalIgnoreCase))
            .Select(static n => new LinearAssignedIssue(ExternalId.From(n.Id), string.IsNullOrWhiteSpace(n.Identifier) ? n.Id : n.Identifier, n.Title ?? string.Empty, n.State!.Name, n.State.Type!))]);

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
