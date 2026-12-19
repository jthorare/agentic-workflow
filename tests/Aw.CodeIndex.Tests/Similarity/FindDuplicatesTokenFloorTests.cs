using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;

namespace Aw.CodeIndex.Tests.Similarity;

/// <summary>The token floor (issue 5544): small duplicated helpers are caught, one-line trivia is not.</summary>
[Trait("Lane", "unit")]
public sealed class FindDuplicatesTokenFloorTests
{
    private static Dictionary<string, string> Files(params (string Path, string Text)[] files)
        => files.ToDictionary(f => f.Path, f => f.Text, StringComparer.Ordinal);

    private static async Task<DuplicatesAnswer> Answer(string existing, string added)
        => (await (await new DuplicatesHarness().Branch(Files(("web/a.ts", existing)), Files(("web/a.ts", existing), ("web/b.ts", added)))).Check()).Value;

    [Fact]
    public void The_floor_is_16_tokens() => Assert.Equal(16, CodeIndexRules.MinDuplicateTokens);

    [Fact]
    public async Task A_small_selector_helper_of_about_twenty_tokens_is_caught()
    {
        const string selector = "export const isOpen = (s: Status) => s === 'open' || s === 'reopened';";
        const string copy = "export const isLive = (x: Status) => x === 'live' || x === 'paused';";

        var answer = await Answer(selector, copy);

        var finding = Assert.Single(answer.Findings);
        Assert.Equal(("isLive", "isOpen", 1.0), (finding.Symbol, finding.ExistingSymbol, finding.Similarity));
        Assert.Equal(DuplicateSeverity.Issue, finding.Severity);
    }

    [Fact]
    public async Task A_query_fragment_helper_is_caught()
    {
        const string query = "export const byId = (db: Db, id: string) => db.select().from(users).where(eq(users.id, id));";
        const string copy = "export const byKey = (conn: Db, key: string) => conn.select().from(teams).where(eq(teams.id, key));";

        var answer = await Answer(query, copy);

        Assert.Equal(["byKey"], answer.Findings.Select(f => f.Symbol), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("export const double = (x: number) => x * 2;", "export const triple = (y: number) => y * 3;")]
    [InlineData("export const id = (x: number) => x;", "export const same = (v: number) => v;")]
    [InlineData("export const name = () => 'a';", "export const title = () => 'b';")]
    public async Task A_trivial_one_liner_is_never_checked(string existing, string copy)
    {
        var answer = await Answer(existing, copy);

        Assert.Empty(answer.Findings);
        Assert.Equal(0, answer.Checked);
    }
}
