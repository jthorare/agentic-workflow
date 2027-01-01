using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A tap and a reply on a notification, from what iOS hands over to the page or the call it ends in.</summary>
[Trait("Lane", "unit")]
public sealed class NoticeTests : IDisposable
{
    private const string Card = "crd_1";
    private const string Row = "question:nightly@3:12:ask";
    private const string Answer = "POST /sindri/workflow-runs/nightly%403%3A12/nodes/ask/answer";
    private static readonly DateTimeOffset _after = KnownInstants.Epoch.AddMinutes(1);

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
    private readonly NoticeHost _host;
    private PhoneViewModel? _app;

    public NoticeTests()
    {
        _host = new NoticeHost(_rig.Ports());
        Waits(risk: "false");
        _rig.Sindri.On(Answer, """{"run":"nightly@3:12","node":"ask","answer":"ship it","answeredBy":"phone"}""");
        _rig.Sindri.On("GET /sindri/board-cards/" + Card, """{"links":[{"kind":"run","reference":"nightly@3:12"}]}""");
        _rig.Sindri.On("GET /sindri/mate/messages", """{"conversation":"conv-1","state":"idle","messages":[]}""");
        _rig.Sindri.On("POST /sindri/mate/messages", """{"id":"m1","outcome":"delivered"}""");
    }

    public void Dispose() => _host.Dispose();

    [Fact]
    public void A_reply_to_a_low_risk_question_is_sent_without_a_screen() => OnPhone(async note =>
    {
        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        Assert.Equal([Answer], Sent(), StringComparer.Ordinal);
        Assert.Contains(_rig.Sindri.Bodies, static b => b.Contains("ship it", StringComparison.Ordinal));
        Assert.Empty(_rig.Notices.NotSent);
    });

    [Theory]
    [InlineData("true")]
    [InlineData("null")]
    public void The_computers_own_risk_decides_and_the_reply_is_kept(string risk) => OnPhone(async note =>
    {
        Waits(risk);

        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        Assert.Empty(Sent());
        Assert.Equal("ship it", Assert.Single(_rig.Notices.NotSent)["reply"]);
    });

    [Fact]
    public void A_question_asked_after_the_notification_is_not_answered() => OnPhone(async note =>
    {
        Waits("false", since: "2026-01-01T00:02:00Z");

        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        Assert.Empty(Sent());
        _ = Assert.Single(_rig.Notices.NotSent);
    });

    [Fact]
    public void A_risky_notification_has_no_reply_even_when_one_comes() => OnPhone(async note =>
    {
        await _host.Replied(note(NoticeCategories.HighRisk, Card), NoticeCategories.ReplyAgent, "ship it");

        Assert.Empty(Sent());
        _ = Assert.Single(_rig.Notices.NotSent);
    });

    [Fact]
    public void The_lock_keeps_a_reply_to_the_Mate_until_the_owner_allows_it() => OnPhone(async note =>
    {
        await _host.Replied(note(NoticeCategories.MateUpdate, arg2: null), NoticeCategories.ReplyMate, "yes");
        Assert.Empty(Sent());
        _ = Assert.Single(_rig.Notices.NotSent);

        _host.Book.NoteMateReplies(on: true);
        await _host.Replied(note(NoticeCategories.MateUpdate, arg2: null), NoticeCategories.ReplyMate, "yes");
        Assert.Equal(["POST /sindri/mate/messages"], Sent(), StringComparer.Ordinal);
        _ = Assert.Single(_rig.Notices.NotSent);
    });

    [Fact]
    public void A_computer_that_never_answers_ends_within_22_seconds_with_the_reply_kept() => OnPhone(async note =>
    {
        var held = _rig.Sindri.Hold("GET /sindri/needs-you");
        var replied = _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");
        await _rig.Until(() => _rig.Sindri.Calls.Contains("GET /sindri/needs-you", StringComparer.Ordinal));
        Assert.False(replied.IsCompleted);

        _rig.Clock.Advance(NoticeHost.ReplyWithin);
        await replied;

        Assert.Equal("ship it", Assert.Single(_rig.Notices.NotSent)["reply"]);
        held.SetResult();
    });

    [Fact]
    public void A_reply_that_failed_is_back_in_the_questions_box() => OnPhone(async note =>
    {
        Waits("true");
        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        var home = await OpenApp();

        var tab = Assert.IsType<NeedsYouViewModel>(home.Pages.Single(static p => p.Id == PhoneTabId.NeedsYou).Model);
        await _rig.Until(() => tab.HoldsText);
        Assert.Equal(("Needs You", "ship it"), (home.Tab, Assert.Single(tab.Cards).Reply));
        Assert.Empty(Sent());
    });

    [Fact]
    public void A_reply_that_failed_is_back_in_the_box_of_a_tab_that_was_just_read() => OnPhone(async note =>
    {
        Waits("true");
        await _host.Tapped(note(NoticeCategories.NeedsYou, arg2: null));
        var home = await OpenApp();
        var page = home.Pages.Single(static p => p.Id == PhoneTabId.NeedsYou);
        var tab = Assert.IsType<NeedsYouViewModel>(page.Model);
        await _rig.Until(() => tab.Cards.Count == 1 && page is { IsStale: false, HoldsTo: > 0 });

        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        await _rig.Until(() => tab.HoldsText);
        Assert.Equal("ship it", Assert.Single(tab.Cards).Reply);
    });

    [Fact]
    public void A_reply_whose_question_is_gone_is_shown() => OnPhone(async note =>
    {
        _rig.Sindri.On(Support.Waits.Rows, Rows(string.Empty));
        await _host.Replied(note(NoticeCategories.NeedsYou, Card), NoticeCategories.ReplyAgent, "ship it");

        var home = await OpenApp();

        var tab = Assert.IsType<NeedsYouViewModel>(home.Pages.Single(static p => p.Id == PhoneTabId.NeedsYou).Model);
        await _rig.Until(() => tab.Refused.Text is not null);
        Assert.Contains("ship it", tab.Refused.Text, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(NoticeCategories.NeedsYou, "Needs You")]
    [InlineData(NoticeCategories.HighRisk, "Needs You")]
    [InlineData(NoticeCategories.MateUpdate, "Mate")]
    [InlineData(NoticeCategories.PrReady, "Reviews")]
    public void Foreground_notification_taps_route_to_matching_ComputerId_behind_LockGate(string category, string tab) => OnPhone(async note =>
    {
        await _host.Tapped(note(category, arg2: null));
        StartApp();
        _ = Assert.IsType<LockViewModel>(App.Screen);
        Assert.Null(App.Session.Current);

        var home = await OpenApp();

        Assert.Equal((PhoneRig.Work.Id, tab), (home.Computer.Id, home.Tab));
        Assert.Null(home.NavigationNotice);
        Assert.True(await _host.Covers(note(category, arg2: null)));
    });

    [Fact]
    public void A_tap_on_a_ready_pull_request_opens_it_in_Reviews() => OnPhone(async note =>
    {
        await _host.Tapped(note(NoticeCategories.PrReady, arg2: null));

        var home = await OpenApp();

        var tab = Assert.IsType<ReviewsViewModel>(home.Pages.Single(static p => p.Id == PhoneTabId.Reviews).Model);
        Assert.Equal(("Reviews", ReviewWords.Ref("demo/app", 7)), (home.Tab, tab.Panes.Picked?.Id));
    });

    [Fact]
    public void A_tap_waits_for_the_form_that_is_being_filled_in() => OnPhone(async note =>
    {
        StartApp();
        await Assert.IsType<LockViewModel>(App.Screen).Unlock.Run();
        await Assert.IsType<ComputersViewModel>(App.Screen).Add.Run();
        var form = Assert.IsType<ComputerFormViewModel>(App.Screen);
        form.Name = "third";

        await _host.Tapped(note(NoticeCategories.NeedsYou, arg2: null));

        Assert.Same(form, App.Screen);
        Assert.Equal(PhoneLabels.NoticeWaits, App.NavigationNotice);
        await form.Cancel.Run();
        await _rig.Until(() => App.Screen is HomeViewModel home && string.Equals(home.Tab, "Needs You", StringComparison.Ordinal));
        Assert.Null(App.NavigationNotice);
    });

    [Fact]
    public void A_notification_of_an_unknown_computer_says_so() => OnPhone(async _ =>
    {
        StartApp();
        await Assert.IsType<LockViewModel>(App.Screen).Unlock.Run();

        await _host.Tapped(Note(new string('0', 32), NoticeCategories.NeedsYou, target: null));

        Assert.Equal(PhoneLabels.NoticeUnknown, App.NavigationNotice);
    });

    [Fact]
    public void Siri_and_notifications_change_one_list_of_computers()
    {
        using var siri = new PhoneIntentHost(_rig.Ports());
        using var notices = new NoticeHost(siri.Ports, siri.Book);

        siri.Book.NoteWanted(PhoneRig.Studio.Id, wanted: true);
        notices.Book.NoteMateReplies(on: true);

        Assert.Same(siri.Book, notices.Book);
        Assert.Equal((true, true), (_rig.Store.Data.Computers[0].WantsNotices, _rig.Store.Data.MateReplies));
    }

    private PhoneViewModel App => _app ?? throw new InvalidOperationException("the app has no screen yet");

    private void StartApp()
    {
        _app = new PhoneViewModel(_rig.Ports(), Phone.Views.PhoneTabs.All, _host.Book);
        _host.Attach(_app);
    }

    private async Task<HomeViewModel> OpenApp()
    {
        if (_app is null)
        {
            StartApp();
        }

        await Assert.IsType<LockViewModel>(App.Screen).Unlock.Run();
        await _rig.Until(() => App.Screen is HomeViewModel { IsLive: true } home && !string.Equals(home.Tab, "Boards", StringComparison.Ordinal));
        return Assert.IsType<HomeViewModel>(App.Screen);
    }

    // The phone is paired with the work laptop, and the notification comes from there.
    private void OnPhone(Func<Func<string, string?, PhoneNote>, Task> flow) => UiPump.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Work);
        var install = (await _rig.Secrets.Load(PhoneRig.Work.Id, CancellationToken.None)).Paired!.Install.Value;
        await flow((category, target) => Note(install, category, target));
    });

    private static PhoneNote Note(string install, string category, string? target) => PhoneNote.Read(
        name => name switch { "open" => install, "category" => category, "target" => target, "repo" => "demo/app", "pr" => "7", _ => null }, _after, own: false)!;

    private IEnumerable<string> Sent() => _rig.Sindri.Calls.Where(static c => c.StartsWith("POST /sindri/", StringComparison.Ordinal) && !c.EndsWith("/seen", StringComparison.Ordinal));

    private void Waits(string risk, string since = "2026-01-01T00:00:00Z") => _rig.Sindri.On(Support.Waits.Rows, Rows(
        $$"""{"id":"{{Row}}","kind":"question","label":"workflow","subject":null,"item":null,"title":"Push it?","reason":"a run asks","repo":null,"urgency":"colour","since":"{{since}}","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","highRisk":{{risk}},"takesText":true,"ask":4}"""));

    private static string Rows(string rows) => $$$"""{"rows":[{{{rows}}}],"empty":null,"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}}""";
}
