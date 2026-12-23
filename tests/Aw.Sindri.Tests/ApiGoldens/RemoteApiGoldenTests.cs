namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The Remote group of API goldens (<see cref="ApiScenarios.Groups"/>): where remote access stands, a class of its own so it runs in parallel with the other groups.</summary>
public sealed class RemoteApiGoldenTests
{
    public static TheoryData<string, string> Rows() => ApiGoldenRows.Of("Remote");

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [MemberData(nameof(Rows))]
    public Task Api_answer_matches_its_golden_file(string slug, string scenario) => ApiGoldenRows.Match(slug, scenario, TestContext.Current.CancellationToken);
}
