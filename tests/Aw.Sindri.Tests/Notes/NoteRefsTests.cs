using System.Globalization;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteRefsTests
{
    private static string Show(string text, string? repo = null) =>
        string.Join(" | ", NoteRefs.Parse(text, repo).Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Kind} {r.Repo} {r.Number} {r.Key} '{text.Substring(r.Start, r.Length)}'")));

    private static void Is(string expected, string text, string? repo = null)
    {
        var shown = Show(text, repo);

        Assert.True(shown == expected, $"refs were [{shown}], wanted [{expected}] (Part of #3038)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_PR_URL_is_one_reference_with_its_files_tab_and_anchor()
    {
        Is("GitHubPullRequest acme/api 2071  'https://github.com/acme/api/pull/2071/files#diff-1'", "see https://github.com/acme/api/pull/2071/files#diff-1 now");
    }

    [Fact, Trait("Lane", "unit")]
    public void An_issue_URL_is_an_issue()
    {
        Is("GitHubIssue acme/api 12  'https://github.com/acme/api/issues/12'", "x https://github.com/acme/api/issues/12.");
    }

    [Fact, Trait("Lane", "unit")]
    public void Owner_repo_hash_number_is_a_GitHub_item_and_a_bare_number_needs_the_default_repo()
    {
        Is("GitHubItem acme/api 12  'acme/api#12'", "fix acme/api#12 and #7");
        Is("GitHubItem acme/api 12  'acme/api#12' | GitHubItem acme/web 7  '#7'", "fix acme/api#12 and #7", "acme/web");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_Linear_key_and_a_Linear_URL_are_Linear()
    {
        Is("Linear  0 ENG-45 'ENG-45' | Linear  0 ABC-1 'https://linear.app/acme/issue/ABC-1/fix-the-thing'", "ENG-45 then https://linear.app/acme/issue/ABC-1/fix-the-thing");
    }

    [Fact, Trait("Lane", "unit")]
    public void Code_fences_inline_code_and_wiki_links_are_skipped()
    {
        Is("Linear  0 ABC-2 'ABC-2' | Linear  0 ABC-3 'ABC-3'", "```\nacme/api#1\nABC-9\n```\n`ABC-1` ok ABC-2 [[ABC-4]] [[note]] ABC-3");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("UTF-8 and SHA-256 and ISO-8601")]
    [InlineData("https://example.com/ABC-1")]
    [InlineData("CVE-2024-1234")]
    [InlineData("a#b and C#")]
    public void Things_that_only_look_like_a_reference_are_not_one(string text)
    {
        Is(string.Empty, text, "acme/api");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("- [ ] fix login\n- other", 0, "ENG-9", "- [ ] ENG-9\n- other")]
    [InlineData("a\n  1. do it", 1, "ENG-9", "a\n  1. ENG-9")]
    [InlineData("\t* thing", 0, "ENG-9", "\t* ENG-9")]
    [InlineData("plain text\nb", 0, "ENG-9", "ENG-9\nb")]
    [InlineData("a\r\nb", 0, "ENG-9", "ENG-9\r\nb")]
    public void The_line_becomes_the_reference_and_keeps_its_indent_and_marker(string text, int line, string newRef, string expected)
    {
        var result = NoteRefs.ReplaceLine(text, line, newRef);

        Assert.True(result == expected, $"result was '{result}', wanted '{expected}' (Part of #3038)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("a\nb", 2, "ENG-9")]
    [InlineData("a\nb", -1, "ENG-9")]
    [InlineData("a", 0, "")]
    [InlineData("a", 0, "  ")]
    [InlineData("a", 0, "ENG-9\nmore")]
    public void A_missing_line_or_a_bad_reference_changes_nothing(string text, int line, string newRef)
        => Assert.True(NoteRefs.ReplaceLine(text, line, newRef) is null, string.Create(CultureInfo.InvariantCulture, $"'{newRef}' on line {line} was accepted (Part of #3038)"));
}
