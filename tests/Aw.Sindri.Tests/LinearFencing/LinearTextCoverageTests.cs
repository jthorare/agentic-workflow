using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.LinearConnection;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Features.ListLinearProjects;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.LinearFencing;

/// <summary>
/// Every text field of every Linear route's answer is in that route's fence plan or listed below with why it needn't be. A new Linear route fails until it has a row,
/// and a new text field fails until it is fenced or listed. It reads the answer's type, so a field no fixture fills is still seen; that the route applies the plan is pinned per route.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LinearTextCoverageTests
{
    private const string Id = "an id, key or cursor";
    private const string Ours = "a word or sentence Sindri writes";
    private const string Own = "the caller's own text";
    private const string Link = "a link or color Linear builds";

    private static readonly (string Route, Type Answer, FencePlan? Plan)[] _routes =
    [
        ("GET /sindri/linear/connection", typeof(LinearConnectionView), FencePlan.LinearTeams),
        ("POST /sindri/linear/connection/teams", typeof(ListLinearTeamsResponse), FencePlan.LinearTeams),
        ("POST /sindri/linear/connection", typeof(SaveLinearConnectionResponse), null),
        ("DELETE /sindri/linear/connection/write", typeof(RemoveLinearWriteKeyResponse), null),
        ("GET /sindri/linear/issues", typeof(ListLinearIssuesResponse), FencePlan.LinearIssues),
        ("GET /sindri/linear/issues/{key}", typeof(GetLinearIssueResponse), FencePlan.LinearIssue),
        ("POST /sindri/linear/issues/{key}/change", typeof(LinearChangeApplied), FencePlan.LinearIssueChanged),
        ("POST /sindri/linear/issues/{key}/comments", typeof(CommentLinearIssueResponse), FencePlan.LinearCommentWritten),
        ("POST /sindri/linear/issues", typeof(CreateLinearIssueResponse), FencePlan.LinearIssueCreated),
        ("GET /sindri/linear/triage", typeof(GetLinearTriageResponse), FencePlan.LinearTriage),
        ("POST /sindri/linear/triage/{key}/act", typeof(ActLinearTriageResponse), null),
        ("POST /sindri/linear/triage/on-call", typeof(SetLinearTriageOnCallResponse), FencePlan.LinearOnCall),
        ("GET /sindri/linear/since", typeof(LinearSinceResponse), FencePlan.LinearSince),
        ("GET /sindri/linear/lookups/{team}", typeof(LinearLookupsResponse), FencePlan.LinearLookups),
        ("GET /sindri/projects/linear", typeof(ListLinearProjectsResponse), FencePlan.LinearProjects),
        ("GET /sindri/linear/projects/{project}", typeof(LinearProjectWriteView), FencePlan.LinearProjectLive),
        ("POST /sindri/linear/projects", typeof(CreateLinearProjectResponse), Under("project", FencePlan.LinearProjectLive)),
        ("POST /sindri/linear/projects/{project}/change", typeof(LinearProjectChangeApplied), Under("project", FencePlan.LinearProjectLive)),
        ("POST /sindri/linear/projects/{project}/change", typeof(LinearProjectWriteView), FencePlan.LinearProjectLive),
        ("POST /sindri/linear/projects/{project}/change", typeof(LinearFieldConflict), FencePlan.LinearConflictField),
        ("POST /sindri/linear/issues/{key}/change", typeof(LinearFieldConflict), FencePlan.LinearConflictField),
        ("POST /sindri/linear/projects/{project}/updates", typeof(PostLinearProjectUpdateResponse), null),
    ];

    private static FencePlan Under(string member, FencePlan plan) => new(plan.Source, [.. plan.Fields.Select(f => f with { Path = $"{member}.{f.Path}" })]);

    // why: by the declaring record and property, so one reason covers a shared row type wherever it is nested
    private static readonly Dictionary<string, string> _plain = new(StringComparer.Ordinal)
    {
        ["LinearFieldConflict.Field"] = Ours, ["LinearFieldConflict.Opened"] = Own, ["LinearKeyStateView.State"] = Ours, ["LinearSavedWriteView.State"] = Ours, ["SaveLinearConnectionResponse.ProfileHash"] = Id, ["RemoveLinearWriteKeyResponse.ProfileHash"] = Id,
        ["LinearConnectionTeamView.Id"] = Id, ["LinearConnectionTeamView.Key"] = Id,
        ["LinearIssueRowView.Key"] = Id, ["LinearIssueRowView.Record"] = Id, ["LinearIssueRowView.Url"] = Link, ["LinearTeamView.Id"] = Id, ["LinearTeamView.Key"] = Id,
        ["LinearStateView.Id"] = Id, ["LinearStateView.Type"] = Ours, ["LinearPersonView.Id"] = Id, ["LinearNamedView.Id"] = Id, ["LinearCycleView.Id"] = Id,
        ["LinearLabelView.Id"] = Id, ["LinearLabelView.Color"] = Link, ["LinearItemLinkView.Item"] = Id, ["LinearItemLinkView.ItemState"] = Ours,
        ["LinearPrView.Url"] = Link, ["LinearPrView.Review"] = Ours, ["ListLinearIssuesResponse.Group"] = Ours, ["ListLinearIssuesResponse.Next"] = Id,
        ["LinearFeedView.State"] = Ours, ["LinearFeedView.Code"] = Ours, ["GetLinearIssueResponse.Key"] = Id, ["GetLinearIssueResponse.Record"] = Id, ["GetLinearIssueResponse.Url"] = Link,
        ["LinearCommentView.Id"] = Id, ["LinearCommentView.ParentId"] = Id, ["LinearWriteGateView.Code"] = Ours,
        ["LinearChangeApplied.Outcome"] = Ours, ["LinearChangeApplied.Warning"] = Ours, ["CommentLinearIssueResponse.Outcome"] = Ours, ["CommentLinearIssueResponse.ClientId"] = Id,
        ["CommentLinearIssueResponse.Warning"] = Ours, ["CreateLinearIssueResponse.Outcome"] = Ours, ["CreateLinearIssueResponse.ClientId"] = Id, ["CreateLinearIssueResponse.Warning"] = Ours,
        ["LinearTriageOnCallView.AssigneeId"] = Id, ["LinearTriageOnCallView.BugLabelId"] = Id, ["LinearTriageOnCallView.WorkflowSlug"] = Id, ["LinearTriageOnCallView.DestinationSummary"] = Ours,
        ["ActLinearTriageResponse.Outcome"] = Ours, ["ActLinearTriageResponse.Key"] = Id, ["ActLinearTriageResponse.Action"] = Ours, ["ActLinearTriageResponse.ClientId"] = Id,
        ["ActLinearTriageResponse.RunId"] = Id, ["ActLinearTriageResponse.WorkflowStatus"] = Ours, ["ActLinearTriageResponse.Message"] = Ours,
        ["LinearSinceResponse.Marker"] = Id, ["LinearSinceItem.Kind"] = Ours, ["LinearSinceItem.Key"] = Id, ["LinearPerson.Uuid"] = Id,
        ["LinearTeamRef.Uuid"] = Id, ["LinearTeamRef.Key"] = Id, ["LinearStateOption.Uuid"] = Id, ["LinearStateOption.Type"] = Ours, ["LinearMemberOption.Uuid"] = Id,
        ["LinearLabelOption.Uuid"] = Id, ["LinearLabelOption.Color"] = Link, ["LinearCycleOption.Uuid"] = Id,
        ["ListLinearProjectsResponse.Error"] = Ours, ["LinearProjectChoice.Key"] = Id, ["LinearProjectChoice.Url"] = Link,
        ["CreateLinearProjectResponse.Outcome"] = Ours, ["CreateLinearProjectResponse.ClientId"] = Id, ["CreateLinearProjectResponse.Warning"] = Ours,
        ["LinearProjectChangeApplied.Outcome"] = Ours, ["LinearProjectChangeApplied.Warning"] = Ours,
        ["LinearProjectWriteView.Project"] = Id, ["LinearProjectWriteView.Url"] = Link, ["LinearProjectWriteView.State"] = Ours, ["LinearProjectWriteView.LeadId"] = Id, ["LinearProjectWriteView.Teams"] = Id,
        ["PostLinearProjectUpdateResponse.Outcome"] = Ours, ["PostLinearProjectUpdateResponse.ClientId"] = Id, ["PostLinearProjectUpdateResponse.Project"] = Id, ["PostLinearProjectUpdateResponse.Warning"] = Ours,
        ["LinearProjectUpdateView.Id"] = Id, ["LinearProjectUpdateView.Health"] = Ours, ["LinearProjectUpdateView.Body"] = Own, ["LinearProjectUpdateView.AuthorId"] = Id,
    };

    [Fact]
    public void Every_text_field_is_fenced_or_listed_with_a_reason()
    {
        var open = new List<string>();
        foreach (var (route, answer, plan) in _routes)
        {
            var fenced = plan?.Fields.Select(static f => f.Path.Replace("[]", "", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal) ?? [];
            var seen = Texts(answer, "").ToList();
            open.AddRange(seen.Where(t => !fenced.Contains(t.Path) && !_plain.ContainsKey(t.Member)).Select(t => $"{route}: {t.Path} ({t.Member}) is neither fenced nor listed"));
            open.AddRange(fenced.Except(seen.Select(static t => t.Path), StringComparer.Ordinal).Select(p => $"{route}: the plan names {p}, which the answer has no text at"));
        }

        Assert.Empty(open);
    }

    [Fact]
    public async Task Every_linear_route_has_a_row()
    {
        await using var host = await LinearReadScenarios.Start("linear-since", "empty", TestContext.Current.CancellationToken);

        var mapped = host.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(static e => e.RoutePattern.RawText is { } raw && (raw.StartsWith("/sindri/linear/", StringComparison.Ordinal) || raw == "/sindri/projects/linear"))
            .SelectMany(static e => e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Select(m => $"{m} {e.RoutePattern.RawText}"))
            .ToList();

        Assert.NotEmpty(mapped);
        Assert.Empty(mapped.Except(_routes.Select(static r => r.Route), StringComparer.Ordinal));
    }

    // every string, list of strings and raw JSON value under a record of ours; typed ids, enums, numbers and dates are structs and are not text
    private static IEnumerable<(string Path, string Member)> Texts(Type record, string at)
    {
        foreach (var property in record.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
            {
                continue;
            }

            var path = at + (property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name));
            var type = property.PropertyType;
            var item = type != typeof(string) && type.IsGenericType ? type.GetGenericArguments()[0] : type;
            if (item == typeof(string) || item == typeof(JsonElement))
            {
                yield return (path, $"{record.Name}.{property.Name}");
            }
            else if (item.IsClass && item.Namespace?.StartsWith("Aw.", StringComparison.Ordinal) == true)
            {
                foreach (var inner in Texts(item, path + "."))
                {
                    yield return inner;
                }
            }
        }
    }
}
