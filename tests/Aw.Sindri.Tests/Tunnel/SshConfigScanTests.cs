using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>What the ssh config lists as hosts to suggest, and which files it pulls in (tunnel design 2).</summary>
public sealed class SshConfigScanTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_host_line_lists_each_alias()
    {
        Assert.Equal(["a", "b"], SshConfigScan.Of("Host a b\n").Aliases);
    }

    [Fact, Trait("Lane", "unit")]
    public void Wildcard_and_negated_patterns_are_not_hosts()
    {
        Assert.Empty(SshConfigScan.Of("Host *\nHost *.corp\n").Aliases);
        Assert.Equal(["good"], SshConfigScan.Of("Host !bad good\n").Aliases);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("HOST upper")]
    [InlineData("host upper")]
    [InlineData("Host=upper")]
    [InlineData("Host = upper")]
    [InlineData("Host \"upper\"")]
    public void The_keyword_is_case_insensitive_and_takes_equals_blanks_or_quotes(string line)
    {
        Assert.Equal(["upper"], SshConfigScan.Of(line).Aliases);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_quoted_alias_and_a_plain_one_are_both_read()
    {
        Assert.Equal(["q1", "q2"], SshConfigScan.Of("Host \"q1\" q2").Aliases);
    }

    [Fact, Trait("Lane", "unit")]
    public void Comments_blank_lines_and_Match_blocks_add_nothing()
    {
        var scan = SshConfigScan.Of("# Host hidden\n\n   \nMatch host x\n  User joi\n");

        Assert.Empty(scan.Aliases);
        Assert.Empty(scan.Includes);
    }

    [Fact, Trait("Lane", "unit")]
    public void Include_lines_land_in_order_with_quoted_paths_kept_whole()
    {
        var scan = SshConfigScan.Of("Include conf.d/*\nHost a\nInclude ~/.ssh/extra \"two words\"\n");

        Assert.Equal(["conf.d/*", "~/.ssh/extra", "two words"], scan.Includes);
        Assert.Equal(["a"], scan.Aliases);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_alias_the_host_gate_refuses_is_left_out()
    {
        Assert.Equal(["ok"], SshConfigScan.Of("Host a:b ok -dash\n").Aliases);
    }

    [Fact, Trait("Lane", "unit")]
    public void Windows_line_endings_do_not_stay_in_the_alias()
    {
        Assert.Equal(["a"], SshConfigScan.Of("Host a\r\n").Aliases);
    }
}
