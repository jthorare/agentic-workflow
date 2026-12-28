namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The Workshop group of API goldens (<see cref="ApiScenarios.Groups"/>): the steps that start a repo's app and a person's yes to them, a class of its own so it runs in parallel with the other groups.</summary>
public sealed class WorkshopApiGoldenTests
{
    public static TheoryData<string, string> Rows() => ApiGoldenRows.Of("Workshop");

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [MemberData(nameof(Rows))]
    public Task Api_answer_matches_its_golden_file(string slug, string scenario) => ApiGoldenRows.Match(slug, scenario, TestContext.Current.CancellationToken);
}
