using System.Globalization;
using System.Net;
using System.Text;
using Aw.Forge.Core;

namespace Aw.Forge.Tests.GitHub;

/// <summary>What CheckLog answers of a long job log: the first failures and the end, with secrets gone (issue 6774).</summary>
public sealed partial class GitHubForgeTests
{
    private static async Task<string> LogOf(string log)
    {
        var http = Checks(ActionsRun("2", "failure")).OnRaw(HttpMethod.Get, "/repos/acme/widgets/actions/jobs/2/logs", Encoding.UTF8.GetBytes(log));
        var (forge, _, _) = Build(http);
        var excerpt = await forge.CheckLog(Pull(), "build", TestContext.Current.CancellationToken);
        Assert.True(excerpt.Value.Lines.Length <= ForgeLimits.LogExcerptCharacters);
        return excerpt.Value.Lines;
    }

    private static string Noise(int lines, string word = "restoring package") =>
        string.Join('\n', Enumerable.Range(1, lines).Select(i => string.Create(CultureInfo.InvariantCulture, $"{word} {i}")));

    [Theory]
    [InlineData("", "^[")]
    [InlineData("2026-01-01T00:00:00.0000000Z ", "^[")]
    [InlineData("2026-01-01T00:00:00.0000000Z ", "\u001b")]
    public async Task CheckLog_of_a_real_CI_log_names_the_failed_test_with_what_it_expected_and_got(string stamp, string escape)
    {
        var real = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "GitHub", "Logs", "ci-failed-test.txt"), TestContext.Current.CancellationToken);

        var excerpt = await LogOf(string.Join('\n', real.Replace("^[", escape, StringComparison.Ordinal).Split('\n').Select(line => stamp + line)));

        Assert.Contains("PhoneTerminalKeyRowTests.A_swipe_that_starts_on_a_key_presses_nothing", excerpt, StringComparison.Ordinal);
        Assert.Contains("Expected: <generated>", excerpt, StringComparison.Ordinal);
        Assert.Contains("Actual:   List<string> []", excerpt, StringComparison.Ordinal);
        Assert.Contains("##[error]Process completed with exit code 2.", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("\u001b", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("^[[", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("x64) passed (", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("shm-tmp:", excerpt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not ok - the hook blocks a push to main", "  expected: 2")]
    [InlineData("FAIL: the lock is taken", "  want: held")]
    [InlineData("src/Orders/Order.cs(12,5): error CS0103: The name 'total' does not exist [src/Orders/Orders.csproj]", "Build FAILED.")]
    public async Task CheckLog_keeps_the_first_failure_when_many_later_lines_look_like_one(string failure, string detail)
    {
        var log = Noise(50_000) + "\n" + failure + "\n" + detail + "\n" + Noise(500, "warning: a fetch failed, error ignored") + "\n##[error]Process completed with exit code 1.\n" + Noise(100, "cleaning");

        var excerpt = await LogOf(log);

        Assert.Contains(failure + "\n" + detail, excerpt, StringComparison.Ordinal);
        Assert.EndsWith("exit code 1.", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckLog_redacts_before_it_cuts()
    {
        var token = "ghp_" + new string('a', 36);   // built so that no scanner reads it as a real one

        var excerpt = await LogOf("error: " + new string('x', 180) + " " + token + " " + new string('y', 70) + " " + token);

        Assert.DoesNotContain("aaaaaaaa", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckLog_of_a_log_store_that_fails_is_unavailable()
    {
        var http = Checks(ActionsRun("2", "failure")).On(HttpMethod.Get, "/repos/acme/widgets/actions/jobs/2/logs", HttpStatusCode.BadGateway);
        var (forge, _, _) = Build(http);

        var excerpt = await forge.CheckLog(Pull(), "build", TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Unavailable.Code, excerpt.Error.Code);
    }
}
