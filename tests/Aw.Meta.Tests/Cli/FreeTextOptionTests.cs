using Aw.Meta.Host.Commands;

namespace Aw.Meta.Tests.Cli;

/// <summary>Issue 4604: worktree-keep's --reason is free text, so its value may start with "-" or "--"; no other option changes.</summary>
public sealed class FreeTextOptionTests
{
    private static readonly CommandSpec _keep = WorktreeKeepCommand.Entry.Spec;

    [Theory, Trait("Lane", "unit")]
    [InlineData("-")]
    [InlineData("--")]
    [InlineData("-3 trees left")]
    [InlineData("--dry-run of the shots job")]
    [InlineData("--force")]
    public void A_reason_that_starts_with_a_dash_is_taken_as_the_reason(string reason)
    {
        var line = CommandLine.Parse(["/wt/feat", "--reason", reason], _keep, out var problem);

        Assert.Equal(string.Empty, problem);
        Assert.Equal(reason, Assert.IsType<CommandLine>(line)["reason"]);
        Assert.Equal(["/wt/feat"], line.Positionals);
        Assert.False(line.Has("release"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dashed_reason_before_the_json_flag_leaves_the_flag_a_flag()
    {
        var line = CommandLine.Parse(["/wt/feat", "--reason", "--force", "--json"], _keep, out _);

        Assert.Equal("--force", Assert.IsType<CommandLine>(line)["reason"]);
        Assert.True(line.Json);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData]
    [InlineData("")]
    [InlineData("--release")]   // the command's own options are never a reason: "--reason --release" forgot the value
    [InlineData("--json")]
    [InlineData("--reason", "x")]
    public void A_reason_with_no_value_is_still_refused(params string[] after)
    {
        Assert.Null(CommandLine.Parse(["/wt/feat", "--reason", .. after], _keep, out var problem));
        Assert.Equal("--reason needs one non-empty value", problem);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_option_that_is_not_free_text_still_refuses_a_value_that_starts_with_two_dashes()
    {
        Assert.Null(CommandLine.Parse(["7", "--reason", "--stale gate"], QueueDropCommand.Entry.Spec, out var problem));
        Assert.Equal("--reason needs one non-empty value", problem);
    }
}
