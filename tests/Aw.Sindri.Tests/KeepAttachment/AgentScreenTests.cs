using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Attachments;

namespace Aw.Sindri.Tests.KeepAttachment;

/// <summary>Issue 6083: a path is pasted only onto a screen with an input box and no question. The screens are the ones the wake call is tested with.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentScreenTests
{
    [Theory]
    [InlineData("───\n Bash command\n\n Do you want to proceed?\n ❯ 1. Yes\n   2. No\n", false)]
    [InlineData("│ Do you want to proceed?  │\n│ ❯ 1. Yes               │\n", false)]
    [InlineData("  Would you like to run the following command?\n\n› 1. Yes, proceed (y)\n  2. No\n", false)]
    [InlineData("───\n Do you trust the files in this folder?\n\n ❯ 1. Yes, I trust this folder\n   2. No, exit\n", false)]
    [InlineData("a screen with no input box\n$ ", false)]
    [InlineData("", false)]
    [InlineData("───\n› Ask Codex to do anything\n───\n  model · dir\n", true)]
    [InlineData("\u001b[2m───\u001b[0m\n\u001b[1m❯\u001b[0m \n───\n", true)]
    public void A_path_is_typed_only_at_an_input_box_with_no_question(string screen, bool takes) => Assert.Equal(takes, AgentScreen.Takes(screen.Split('\n')));
}
