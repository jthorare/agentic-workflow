using System.Text.Json.Nodes;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Testing.Fakes;

namespace Aw.Context.Tests.Linear;

/// <summary>What every operation the linear adapter embeds costs at the largest page the code asks for; Linear refuses one over 10,000 points.</summary>
[Trait("Lane", "unit")]
public sealed class LinearOperationCostTests
{
    public static TheoryData<string, int> Costs() => new()
    {
        { "AssignedIssues", 134 },
        { "AttachmentLinkUrl", 66 },
        { "CommentCreate", 66 },
        { "CommentUpdate", 66 },
        { "Document", 5 },
        { "DocumentHits", 677 },
        { "Issue", 382 },
        { "IssueCreate", 65 },
        { "IssueHits", 727 },
        { "IssueUpdate", 65 },
        { "IssuesPull", 7642 },
        { "LiveAttachments", 303 },
        { "LiveComment", 3 },
        { "LiveIssue", 64 },
        { "LiveProject", 60 },
        { "LiveProjectUpdate", 4 },
        { "Lookups", 7132 },
        { "Organization", 2 },
        { "Probe", 4 },
        { "ProjectCreate", 61 },
        { "ProjectUpdate", 61 },
        { "ProjectUpdateCreate", 6 },
        { "ProjectUpdates", 1002 },
        { "Projects", 6822 },
        { "ProjectsPull", 3032 },
        { "Viewer", 2 },
    };

    [Theory]
    [MemberData(nameof(Costs))]
    public void The_largest_page_the_code_asks_for_costs_these_points(string operation, int points)
    {
        var first = operation switch
        {
            "IssuesPull" => LinearFeed.MaxPage,
            "ProjectsPull" => LinearProjectFeed.MaxPage,
            "AssignedIssues" => LinearAssignments.PageSize,
            _ => LinearClient.PageOf(operation),
        };

        Assert.Equal(points, LinearComplexity.Points(LinearOperations.Text(operation), new JsonObject { ["first"] = first }));
        Assert.InRange(points, 1, LinearComplexity.Max);
    }

    [Fact]
    public void Every_embedded_operation_has_its_points_here()
    {
        var embedded = typeof(LinearOperations).Assembly.GetManifestResourceNames()
            .Where(static n => n.StartsWith("linear.", StringComparison.Ordinal) && n.EndsWith(".graphql", StringComparison.Ordinal))
            .Select(static n => n["linear.".Length..^".graphql".Length]);

        Assert.Equal(embedded.Order(StringComparer.Ordinal), Costs().Select(static r => r.Data.Item1).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }
}
