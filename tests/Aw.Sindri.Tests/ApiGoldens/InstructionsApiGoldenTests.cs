namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The Instructions group of API goldens (<see cref="ApiScenarios.Groups"/>): the standing instructions' read and write.</summary>
public sealed class InstructionsApiGoldenTests
{
    public static TheoryData<string, string> Rows() => ApiGoldenRows.Of("Instructions");

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [MemberData(nameof(Rows))]
    public Task Api_answer_matches_its_golden_file(string slug, string scenario) => ApiGoldenRows.Match(slug, scenario, TestContext.Current.CancellationToken);
}
