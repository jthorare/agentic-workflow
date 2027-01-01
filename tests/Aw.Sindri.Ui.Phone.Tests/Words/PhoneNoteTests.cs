using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

/// <summary>What a notification carries came over the network: each field is checked before it leads anywhere.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneNoteTests
{
    private const string Install = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void Notification_categories_require_AuthenticationRequired_split_HighRisk_and_set_placeholder()
    {
        var locked = NoticeCategories.For(PhoneData.New);
        var open = NoticeCategories.For(PhoneData.New with { LockOn = false });
        var allowed = NoticeCategories.For(PhoneData.New with { MateReplies = true });

        Assert.Equal(["SINDRI_NEEDS_YOU", "SINDRI_NEEDS_YOU_HIGH_RISK", "SINDRI_PR_READY", "SINDRI_MATE_UPDATE"], locked.Select(static c => c.Id), StringComparer.Ordinal);
        Assert.All(locked, static c => Assert.Equal("Work waiting in Sindri", c.HiddenText));
        Assert.Equal(["REPLY_AGENT"], Replies(locked), StringComparer.Ordinal);
        Assert.Equal(["REPLY_AGENT", "REPLY_MATE"], Replies(open), StringComparer.Ordinal);
        Assert.Equal(["REPLY_AGENT", "REPLY_MATE"], Replies(allowed), StringComparer.Ordinal);
        Assert.Equal(new NoticeAction("OPEN_NEEDS_YOU", "Open Needs You", TakesText: false), Assert.Single(locked[1].Actions));
    }

    [Theory]
    [InlineData("../x", "1")]
    [InlineData("x/..", "1")]
    [InlineData("a/b/c", "1")]
    [InlineData("a/b?x=1", "1")]
    [InlineData("a/b#x", "1")]
    [InlineData("a/b\n", "1")]
    [InlineData("a/b", "0")]
    [InlineData("a/b", "-1")]
    [InlineData("a/b", "1.5")]
    [InlineData("a/b", null)]
    [InlineData(null, "1")]
    public void A_pull_request_that_is_not_one_leads_nowhere(string? repo, string? pull) =>
        Assert.Null(Read(NoticeCategories.PrReady, repo: repo, pull: pull));

    [Theory]
    [InlineData(NoticeCategories.NeedsYou, "../crd_1")]
    [InlineData(NoticeCategories.NeedsYou, "crd/1")]
    [InlineData(NoticeCategories.NeedsYou, "")]
    [InlineData(NoticeCategories.MateUpdate, "crd_1")]
    [InlineData("SINDRI_WIDGET_REFRESH", null)]
    [InlineData("OTHER", null)]
    public void A_wrong_target_or_kind_leads_nowhere(string category, string? target) => Assert.Null(Read(category, target));

    [Fact]
    public void An_install_id_that_is_not_one_leads_nowhere() =>
        Assert.Null(PhoneNote.Read(static name => name switch { "open" => "studio", "category" => NoticeCategories.NeedsYou, _ => null }, KnownInstants.Epoch, own: false));

    [Fact]
    public void A_good_notification_is_read()
    {
        var pull = Read(NoticeCategories.PrReady, repo: "a.b/c-d_e", pull: "12");
        Assert.Equal(("a.b/c-d_e", 12), (pull!.Repo, pull.Pull));
        Assert.Equal("crd_1", Read(NoticeCategories.NeedsYou, "crd_1")!.Target);
        Assert.NotNull(Read(NoticeCategories.MateUpdate, "0199a2c5-9c83-7d37-8eea-b4aae66dff35"));
    }

    [Fact]
    public void Only_the_phones_own_notice_carries_a_reply()
    {
        var kept = Read(NoticeCategories.NeedsYou, "crd_1")! with { Reply = "ship it" };

        Assert.Equal("ship it", PhoneNote.Read(name => kept.Fields().GetValueOrDefault(name), KnownInstants.Epoch, own: true)!.Reply);
        Assert.Null(PhoneNote.Read(name => kept.Fields().GetValueOrDefault(name), KnownInstants.Epoch, own: false)!.Reply);
        Assert.DoesNotContain("ship it", kept.ToString(), StringComparison.Ordinal);
    }

    private static IEnumerable<string> Replies(IEnumerable<NoticeCategory> kinds) => kinds.SelectMany(static c => c.Actions).Where(static a => a.TakesText).Select(static a => a.Id);

    private static PhoneNote? Read(string category, string? target = null, string? repo = null, string? pull = null) => PhoneNote.Read(
        name => name switch { "open" => Install, "category" => category, "target" => target, "repo" => repo, "pr" => pull, _ => null }, KnownInstants.Epoch, own: false);
}
