using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Tests.Mate;

// Codex: what stands in its input box is somebody's draft, unless it is the dim suggestion (issue 7040).
public sealed partial class SessionTypingScreenTests
{
    private const string Suggested = "\u001b[2mExplain this codebase\u001b[0m";

    [Theory]
    [InlineData("\u2500\u2500\u2500\n\u203a half a thought\n\u2500\u2500\u2500\n  model \u00b7 dir\n")]
    [InlineData("\u203a half a thought\n\n  model \u00b7 dir\n")]
    [InlineData("\u2500\u2500\u2500\n\u203a \u001b[2mhalf\u001b[0m a thought\n\u2500\u2500\u2500\n")]
    public async Task A_draft_in_codex_box_gets_no_keys(string screen)
    {
        var typing = new SessionTyping(Host(shownBefore: screen), _processes);

        Assert.Equal(MateSend.Draft, await Send(typing, "hello"));
        Assert.Empty(Keys());
    }

    [Theory]
    [InlineData("\u2500\u2500\u2500\n\u203a " + Suggested + "\n\u2500\u2500\u2500\n  model \u00b7 dir\n", "\u2500\u2500\u2500\n\u203a hello\n\u2500\u2500\u2500\n  model \u00b7 dir\n")]
    [InlineData("\u203a " + Suggested + "\n\n  model \u00b7 dir\n", "\u203a hello\n\n  model \u00b7 dir\n")]
    public async Task A_dim_suggestion_is_no_draft(string before, string after)
    {
        var typing = new SessionTyping(Host(shownAfterText: after, shownBefore: before), _processes);

        Assert.Equal(MateSend.Delivered, await Send(typing, "hello"));
        Assert.Equal(2, Keys().Length);
    }
}
