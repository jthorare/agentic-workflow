using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Quota;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Wall;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>The daily budget's chip on a Wall pane follows the session's row, and its words carry no glyph and no bare code (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class WallPaneQuotaChipTests
{
    private static SessionRowView Row(SessionQuotaView? quota) => new(
        "claude-code/s1", "claude-code", "Claude Code", "s1", IdKnown: true, "running", Asking: null, "record", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: null, AttachedClients: null, Terminal: null, Session: "s1", Pane: "%1", Socket: null), Lane: null, LaunchId: "LCH-1", StartedAt: null, A.Noon, new SessionFocusView("none", Possible: false, Why: null), "Fix login", Pid: 1, Quota: quota);

    private static WallPaneCardViewModel Card(SessionQuotaView? quota) =>
        new(Row(quota), slotNumber: 1, new FakeTimeProvider(A.Noon), isMac: true, connector: null, static (_, _) => Task.FromResult<string?>(null));

    [Theory]
    [InlineData("Asking", "\u25B2 Extra-usage", false, "$0.42")]
    [InlineData("Paused", "\u2715 SND-QUOTA-001", true, "midnight UTC")]
    [InlineData("Unanswered", "\u2715 SND-QUOTA-001", true, "nobody answered")]
    [InlineData("Approved", "\u25B2 Extra-usage", false, "allowed one request")]
    [InlineData("Fallback", "\u25B2 Switching agent", false, "Another agent")]
    public void Each_state_has_its_chip_and_plain_words(string state, string chip, bool error, string words)
    {
        using var card = Card(new SessionQuotaView(state, 420_000));

        Assert.Equal((true, chip, error), (card.HasQuotaAlert, card.QuotaAlertText, card.IsQuotaError));
        Assert.Contains(words, card.QuotaAlertTip, StringComparison.Ordinal);
        Assert.DoesNotContain(card.QuotaAlertTip, static c => c is '\u25B2' or '\u2715');
        Assert.DoesNotContain("SND-", card.QuotaAlertTip, StringComparison.Ordinal);
    }

    [Fact]
    public void The_chip_goes_when_the_session_fits_again()
    {
        using var card = Card(new SessionQuotaView("Asking", 420_000));

        card.Apply(Row(quota: null));

        Assert.Equal((false, string.Empty), (card.HasQuotaAlert, card.QuotaAlertTip));
    }
}
