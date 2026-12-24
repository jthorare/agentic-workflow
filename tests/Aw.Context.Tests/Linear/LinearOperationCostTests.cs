using System.Text.Json.Nodes;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Testing.Fakes;

namespace Aw.Context.Tests.Linear;

/// <summary>Every operation the linear adapter embeds, asked for its largest page, stays under what Linear accepts for one query.</summary>
[Trait("Lane", "unit")]
public sealed class LinearOperationCostTests
{
    public static TheoryData<string> Operations() =>
        [.. typeof(LinearOperations).Assembly.GetManifestResourceNames()
            .Where(static n => n.StartsWith("linear.", StringComparison.Ordinal) && n.EndsWith(".graphql", StringComparison.Ordinal))
            .Select(static n => n["linear.".Length..^".graphql".Length])];

    [Theory]
    [MemberData(nameof(Operations))]
    public void The_largest_page_the_code_asks_for_stays_under_the_limit(string operation)
    {
        var first = operation switch
        {
            "IssuesPull" => LinearFeed.MaxPage,
            "ProjectsPull" => LinearProjectFeed.MaxPage,
            "AssignedIssues" => LinearAssignments.PageSize,
            _ => LinearClient.PageOf(operation),
        };

        var points = LinearComplexity.Points(LinearOperations.Text(operation), new JsonObject { ["first"] = first });

        Assert.InRange(points, 1, LinearComplexity.Max);
    }
}
