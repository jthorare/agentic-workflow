using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The words for a tmux that can't run an agent, pinned for each computer.</summary>
[Lane(TestLane.Unit)]
public sealed class TmuxProblemTests
{
    [Theory]
    [InlineData(TmuxProblem.NotInstalled, true, "tmux is not installed on this computer. Sindri runs its agents in tmux. Install it with brew install tmux.")]
    [InlineData(TmuxProblem.NotInstalled, false, "tmux is not installed on this computer. Sindri runs its agents in tmux. Install it with your package manager (Ubuntu and Debian: sudo apt install tmux).")]
    [InlineData(TmuxProblem.TooOld, true, "The tmux on this computer is too old. Sindri runs its agents in tmux and needs version 3.2 or newer. Update it with brew upgrade tmux.")]
    [InlineData(TmuxProblem.TooOld, false, "The tmux on this computer is too old. Sindri runs its agents in tmux and needs version 3.2 or newer. Update it with your package manager (Ubuntu and Debian: sudo apt install tmux).")]
    [InlineData(TmuxProblem.Broken, true, "tmux is installed, but it does not run. Sindri runs its agents in tmux. Install it again with brew reinstall tmux.")]
    [InlineData(TmuxProblem.Broken, false, "tmux is installed, but it does not run. Sindri runs its agents in tmux. Install it again with your package manager (Ubuntu and Debian: sudo apt install --reinstall tmux).")]
    [InlineData(TmuxProblem.NoAnswer, true, "tmux is installed, but it did not answer in time.")]
    [InlineData(TmuxProblem.NoAnswer, false, "tmux is installed, but it did not answer in time.")]
    public void Each_problem_has_its_own_words(string code, bool mac, string text) => Assert.Equal(text, TmuxProblem.Of(code, mac).Text);

    [Fact]
    public void Another_failure_is_not_about_the_tmux_program() => Assert.Null(TmuxProblem.In("tmux could not start the session: no space for new pane", mac: false));
}
