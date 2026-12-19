using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The 'sindri remote' commands as argument arrays: the host is one argument after the verb, never part of a shell string.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteCommandsTests
{
    [Fact]
    public void Connect_is_one_keeper_that_ends_when_its_stdin_closes() =>
        Assert.Equal(["remote", "connect", "me@box", "--json", "--exit-on-stdin-close"], RemoteCommands.Connect("me@box"));

    [Fact]
    public void List_and_Disconnect_name_the_host_as_one_argument()
    {
        Assert.Equal(["remote", "list", "--json"], RemoteCommands.List());
        Assert.Equal(["remote", "disconnect", "box", "--json"], RemoteCommands.Disconnect("box", forget: false));
        Assert.Equal(["remote", "disconnect", "box", "--forget", "--json"], RemoteCommands.Disconnect("box", forget: true));
    }

    [Fact]
    public void A_keeper_holds_its_stdin_and_a_short_command_does_not()
    {
        var keeper = RemoteCommands.Info("/opt/sindri", RemoteCommands.Connect("box"), holdInput: true);
        var once = RemoteCommands.Info("/opt/sindri", RemoteCommands.List(), holdInput: false);

        Assert.Equal((true, true, true, false), (keeper.RedirectStandardInput, keeper.RedirectStandardOutput, keeper.RedirectStandardError, keeper.UseShellExecute));
        Assert.False(once.RedirectStandardInput);
        Assert.Equal("/opt/sindri", keeper.FileName);
        Assert.Equal(["remote", "connect", "box", "--json", "--exit-on-stdin-close"], keeper.ArgumentList);
    }

    [Fact]
    public void A_host_with_shell_characters_stays_one_argument()
    {
        var info = RemoteCommands.Info("/opt/sindri", RemoteCommands.Connect("box;rm"), holdInput: true);

        Assert.Equal("box;rm", info.ArgumentList[2]);
        Assert.Equal(5, info.ArgumentList.Count);
    }

    [Fact]
    public void The_apps_ui_driver_variables_are_not_passed_on()
    {
        Environment.SetEnvironmentVariable("AW_UI_DRIVER", "1");
        try
        {
            var info = RemoteCommands.Info("/opt/sindri", RemoteCommands.List(), holdInput: false);

            Assert.False(info.Environment.ContainsKey("AW_UI_DRIVER"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("AW_UI_DRIVER", null);
        }
    }

    [Theory]
    [InlineData("SND-CLI-003 'x' can't be an ssh host\nmore", "SND-CLI-003 'x' can't be an ssh host", "SND-CLI-003")]
    [InlineData("\n\n  plain words  \n", "plain words", "SND-CLI-002")]
    [InlineData("", "", "SND-CLI-002")]
    public void A_refusals_first_line_gives_its_words_and_its_code(string printed, string line, string code) =>
        Assert.Equal((line, code), (RemoteCommands.FirstLine(printed), RemoteCommands.CodeOf(RemoteCommands.FirstLine(printed))));
}
