using Aw.Kernel.Testing;
using Aw.Sindri.Features.RunReviewAction;

namespace Aw.Sindri.Tests.ReviewAction;

/// <summary>The script of a custom review action (#5525 R3): each placeholder becomes one single-quoted word, so a branch name can't add shell syntax.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewActionScriptTests
{
    private static readonly Dictionary<string, string> _values = new(StringComparer.Ordinal)
    {
        ["url"] = "https://github.com/acme/api/pull/7",
        ["number"] = "7",
        ["repo"] = "acme/api",
        ["head"] = "feat/retry",
        ["base"] = "main",
    };

    [Fact]
    public void Each_placeholder_becomes_a_quoted_word() =>
        Assert.Equal("gh pr checkout '7' -R 'acme/api' && open 'https://github.com/acme/api/pull/7' # 'feat/retry' 'main'",
            ReviewActionScript.Build("gh pr checkout {number} -R {repo} && open {url} # {head} {base}", _values));

    [Fact]
    public void A_branch_with_a_single_quote_and_a_command_stays_one_word()
    {
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal) { ["head"] = "x'; rm -rf ~; echo '" };

        Assert.Equal("git switch 'x'\\''; rm -rf ~; echo '\\'''", ReviewActionScript.Build("git switch {head}", values));
    }

    [Fact]
    public void A_placeholder_inside_double_quotes_escapes_what_the_shell_still_reads()
    {
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal) { ["head"] = "a$(b)`c`\"d\\e" };

        Assert.Equal("git switch \"a\\$(b)\\`c\\`\\\"d\\\\e\"", ReviewActionScript.Build("git switch \"{head}\"", values));
    }

    [Fact]
    public void A_placeholder_inside_single_quotes_closes_and_reopens_the_quote()
    {
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal) { ["head"] = "x'y" };

        Assert.Equal("echo 'x'\\''y'", ReviewActionScript.Build("echo '{head}'", values));
    }

    [Fact]
    public void A_value_that_holds_a_placeholder_is_not_replaced_again()
    {
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal) { ["head"] = "{base}" };

        Assert.Equal("echo '{base}' 'main'", ReviewActionScript.Build("echo {head} {base}", values));
    }

    [Fact]
    public void Other_brace_text_stays_as_written() =>
        Assert.Equal("echo ${HOME} {a,b} {unknown} 'main'", ReviewActionScript.Build("echo ${HOME} {a,b} {unknown} {base}", _values));
}
