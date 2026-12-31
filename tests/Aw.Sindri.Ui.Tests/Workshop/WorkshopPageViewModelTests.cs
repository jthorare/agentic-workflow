using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>The Workshop page with a fake engine (issue 7046): what opens, what is refused and named, what a failure says, and when the engine is let go.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopPageViewModelTests
{
    private const string Home = "http://localhost:5173/";
    private const string Own = "That address is Sindri itself. The Workshop shows other apps.";

    private readonly FakeWebEngine _engine = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private WorkshopPageViewModel Shown()
    {
        var page = new WorkshopPageViewModel(_engine, _clock);
        page.SetShown(shown: true);
        return page;
    }

    private WorkshopPageViewModel WithSindri()
    {
        var page = new WorkshopPageViewModel(_engine, _clock, static () => new Uri("http://127.0.0.1:7410/"));
        page.SetShown(shown: true);
        page.SetRemotePort(7411);
        return page;
    }

    private WorkshopPageViewModel Opened()
    {
        var page = Shown();
        page.AddressText = "localhost:5173";
        page.Open();
        _engine.Last.Load(Home);
        return page;
    }

    [Fact]
    public void It_starts_empty_with_no_engine_process_asked_for()
    {
        var page = Shown();

        Assert.Equal((true, false, false, false), (page.IsEmpty, page.IsMissing, page.IsFailed, page.IsPageShown));
        Assert.Empty(_engine.Pages);
        Assert.False(page.CanReload);
    }

    [Fact]
    public void Open_goes_to_the_typed_address_and_says_so_until_it_arrives()
    {
        var page = Shown();
        page.AddressText = "5173";

        page.Open();
        _engine.Last.Say(WebPageStep.Started, Home);

        Assert.Equal(["go " + Home], _engine.Last.Calls);
        Assert.Equal(("localhost:5173", true, true, "Opening localhost:5173…"), (page.AddressText, page.IsPageShown, page.IsLoading, page.Line));

        _engine.Last.Say(WebPageStep.Arrived, Home);
        _engine.Last.Say(WebPageStep.Finished, Home);

        Assert.Equal((false, string.Empty, true), (page.IsLoading, page.Line, page.CanReload));
    }

    [Theory]
    [InlineData("", "Type an address, such as localhost:5173.")]
    [InlineData("two words", "Type an address, such as localhost:5173.")]
    [InlineData("example.com", "example.com is not on this computer. Only localhost, 127.0.0.1 and [::1] open here.")]
    public void An_address_that_cannot_open_is_refused_in_one_line(string typed, string line)
    {
        var page = Shown();
        page.AddressText = typed;

        page.Open();

        Assert.Equal(line, page.Line);
        Assert.Empty(_engine.Pages);
        Assert.True(page.IsEmpty);
    }

    [Theory]
    [InlineData("https://example.com/login", "The page wanted to go to example.com. Only addresses on this computer open here.")]
    [InlineData("mailto:a@b.test", "The page wanted to open a mailto: link. Only addresses on this computer open here.")]
    public void A_link_that_leads_elsewhere_does_not_open_and_is_named(string link, string line)
    {
        var page = Opened();

        Assert.False(_engine.Last.Follow(link));

        Assert.Equal(line, page.Line);
        Assert.True(page.IsPageShown);
        Assert.Equal("localhost:5173", page.AddressText);
    }

    [Fact]
    public async Task The_engine_gets_its_answer_on_its_own_thread_and_nothing_else_happens_there()
    {
        var page = Opened();
        List<string?> changed = [];
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        var opens = await Task.Run(() => _engine.Last.Asks("http://example.com/"), TestContext.Current.CancellationToken);

        Assert.False(opens);
        Assert.Empty(changed);
        _engine.Last.Say(WebPageStep.Refused, "http://example.com/");
        Assert.Equal("The page wanted to go to example.com. Only addresses on this computer open here.", page.Line);
    }

    [Fact]
    public void An_address_that_cannot_be_read_does_not_open_and_the_page_says_so()
    {
        var page = Opened();

        _engine.Last.Say(WebPageStep.Refused);

        Assert.Equal("The page wanted to open an address that Sindri can't read.", page.Line);
    }

    [Fact]
    public void A_message_box_of_the_page_is_refused_in_one_line()
    {
        var page = Opened();

        _engine.Last.Say(WebPageStep.BoxRefused);

        Assert.Equal("The page wanted to show a message box. The Workshop doesn't show those, so the page got the answer Cancel.", page.Line);
        Assert.True(page.IsPageShown);
    }

    [Theory]
    [InlineData("localhost:7410")]
    [InlineData("127.0.0.1:7410/app")]
    [InlineData("[::1]:7411")]
    public void Sindris_own_address_does_not_open(string typed)
    {
        var page = WithSindri();
        page.AddressText = typed;

        page.Open();

        Assert.Equal(Own, page.Line);
        Assert.Empty(_engine.Pages);
    }

    [Fact]
    public void A_link_to_Sindris_own_address_does_not_open()
    {
        var page = WithSindri();
        page.AddressText = "5173";
        page.Open();
        _engine.Last.Load(Home);

        Assert.False(_engine.Last.Follow("http://localhost:7410/"));
        Assert.Equal(Own, page.Line);
        Assert.False(_engine.Last.Follow("http://localhost:7411/app"));
        Assert.True(_engine.Last.Follow("http://localhost:7412/"));
    }

    [Fact]
    public void A_page_that_turns_out_to_be_Sindris_own_is_taken_out()
    {
        var page = Shown();
        page.AddressText = "localhost:7411";
        page.Open();

        page.SetRemotePort(7411);

        Assert.True(_engine.Last.IsClosed);
        Assert.Equal((true, Own), (page.IsEmpty, page.Line));
    }

    [Fact]
    public void A_local_link_opens_and_the_address_follows_it()
    {
        var page = Opened();

        Assert.True(_engine.Last.Follow("http://localhost:5173/next"));
        _engine.Last.Load("http://localhost:5173/next", back: true);

        Assert.Equal(("localhost:5173/next", true, false), (page.AddressText, page.CanGoBack, page.CanGoForward));
    }

    [Fact]
    public void An_empty_frame_of_the_page_opens_without_a_word()
    {
        var page = Opened();

        Assert.True(_engine.Last.Follow("about:blank"));
        Assert.True(_engine.Last.Follow("about:srcdoc"));

        Assert.Equal(string.Empty, page.Line);
    }

    [Fact]
    public void An_address_being_typed_is_kept_when_the_page_moves()
    {
        var page = Opened();
        page.AddressText = "localhost:80";

        _engine.Last.Load("http://localhost:5173/next");

        Assert.Equal("localhost:80", page.AddressText);
    }

    [Fact]
    public void Back_forward_and_reload_reach_the_page()
    {
        var page = Opened();

        page.Back();
        page.Forward();
        page.Reload();

        Assert.Equal(["go " + Home, "back", "forward", "reload"], _engine.Last.Calls);
    }

    [Fact]
    public void An_app_that_does_not_answer_is_named_and_Reload_asks_it_again()
    {
        var page = Shown();
        page.AddressText = "localhost:5173";
        page.Open();
        _engine.Last.Say(WebPageStep.Started, Home);
        _engine.Last.Say(WebPageStep.Failed, Home, reason: "Could not connect to localhost: Connection refused");
        _engine.Last.Say(WebPageStep.Finished, Home);

        Assert.Equal((true, false, false), (page.IsFailed, page.IsPageShown, page.IsLoading));
        Assert.Equal("localhost:5173 doesn't answer", page.FailedTitle);
        Assert.Equal("Could not connect to localhost: Connection refused. Start the app, then try again.", page.FailedReason);

        page.Reload();

        Assert.Equal(["go " + Home, "go " + Home], _engine.Last.Calls);
        Assert.False(page.IsFailed);
    }

    [Fact]
    public void An_app_that_takes_the_call_and_stays_silent_is_named_after_ten_seconds()
    {
        var page = Shown();
        page.AddressText = "localhost:5173";
        page.Open();
        _engine.Last.Say(WebPageStep.Started, Home);

        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal("localhost:5173 hasn't answered for 10 seconds. Still waiting.", page.Line);

        _engine.Last.Load(Home);
        Assert.Equal(string.Empty, page.Line);
    }

    [Fact]
    public void A_page_whose_process_ended_says_so_and_loads_again()
    {
        var page = Opened();

        _engine.Last.Say(WebPageStep.Crashed);

        Assert.Equal((true, "The page stopped", "Its process ended. Try again to load it."), (page.IsFailed, page.FailedTitle, page.FailedReason));
        page.Reload();
        Assert.Equal(2, _engine.Pages.Count);
        Assert.True(_engine.Pages[0].IsClosed);
        Assert.Equal(["go " + Home], _engine.Last.Calls);
    }

    [Fact]
    public void Leaving_the_Workshop_closes_the_page_and_coming_back_opens_the_same_address()
    {
        var page = Opened();
        _engine.Last.Load("http://localhost:5173/next");
        var first = _engine.Last;

        page.SetShown(shown: false);

        Assert.True(first.IsClosed);
        Assert.Null(page.Page);

        page.SetShown(shown: true);

        Assert.Equal(2, _engine.Pages.Count);
        Assert.Equal(["go http://localhost:5173/next"], _engine.Last.Calls);
    }

    [Fact]
    public void A_closed_page_no_longer_reaches_the_Workshop()
    {
        var page = Opened();
        var first = _engine.Last;
        page.SetShown(shown: false);

        first.Say(WebPageStep.Failed, Home, reason: "late");

        Assert.False(first.Follow("http://localhost:5173/late"));
        Assert.Equal((false, string.Empty), (page.IsFailed, page.Line));
    }

    [Fact]
    public async Task Close_ends_when_the_engine_let_the_page_go()
    {
        var page = Opened();
        _engine.Last.HoldsOn = true;

        var closing = page.Close();

        Assert.False(closing.IsCompleted);
        _engine.Last.LetGo();
        await closing;
        page.SetShown(shown: true);
        _ = Assert.Single(_engine.Pages);   // the app is ending: nothing opens again
    }

    [Fact]
    public async Task Close_also_waits_for_a_page_that_was_left_a_moment_before()
    {
        var page = Opened();
        _engine.Last.HoldsOn = true;
        page.SetShown(shown: false);

        var closing = page.Close();

        Assert.False(closing.IsCompleted);
        _engine.Last.LetGo();
        await closing;
    }

    [Fact]
    public void A_missing_engine_says_what_to_install_and_opens_nothing()
    {
        var page = new WorkshopPageViewModel(new FakeWebEngine { Missing = "Install libwebkit2gtk-4.1-0." }, _clock);
        page.SetShown(shown: true);
        page.AddressText = "localhost:5173";

        page.Open();

        Assert.Equal((true, false, "Install libwebkit2gtk-4.1-0."), (page.IsMissing, page.IsEmpty, page.Missing));
        Assert.Null(page.Page);
    }

    [Fact]
    public void A_head_with_no_engine_says_so()
    {
        var page = new WorkshopPageViewModel(engine: null, _clock);

        Assert.Equal((true, "This build of Sindri can't show web pages."), (page.IsMissing, page.Missing));
    }

    [Fact]
    public void ShowApp_with_bootstrap_navigates_bootstrap_keeps_token_out_of_ui_and_rebootstraps_on_reopen()
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        var page = Shown();

        page.ShowApp(new WorkshopPageTarget(frontDoor, bootstrap));

        Assert.Equal(["go " + bootstrap], _engine.Last.Calls);
        Assert.Equal("localhost:4101", page.AddressText);
        Assert.Equal("http://localhost:4101/", page.CurrentAddress);
        Assert.DoesNotContain("secret123", page.Line, StringComparison.Ordinal);

        _engine.Last.Say(WebPageStep.Started, bootstrap);
        Assert.DoesNotContain("secret123", page.Line, StringComparison.Ordinal);
        _engine.Last.Load("http://localhost:4101/");
        Assert.Equal("localhost:4101", page.AddressText);

        page.SetShown(shown: false);
        page.SetShown(shown: true);
        Assert.Equal(2, _engine.Pages.Count);
        Assert.Equal(["go " + bootstrap], _engine.Last.Calls);
        Assert.DoesNotContain("secret123", page.Line, StringComparison.Ordinal);

        _engine.Last.Say(WebPageStep.Failed, bootstrap, reason: "Connection refused");
        Assert.DoesNotContain("secret123", page.FailedTitle, StringComparison.Ordinal);
        Assert.Equal("localhost:4101 doesn't answer", page.FailedTitle);

        page.Reload();
        Assert.Equal(["go " + bootstrap, "go " + bootstrap], _engine.Last.Calls);
    }

    [Fact]
    public void ShowApp_ignores_bootstrap_url_with_mismatched_origin()
    {
        var page = Shown();

        page.ShowApp(new WorkshopPageTarget("http://localhost:4101", "http://localhost:9999/_sindri/bootstrap?token=wrong"));

        Assert.Equal(["go http://localhost:4101/"], _engine.Last.Calls);
        Assert.Equal("localhost:4101", page.AddressText);
    }

    [Fact]
    public void ShowApp_re_bootstraps_after_null_address_failure_or_refusal()
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        var page = Shown();

        page.ShowApp(new WorkshopPageTarget(frontDoor, bootstrap));
        _engine.Last.Say(WebPageStep.Failed, address: null, reason: "Connection refused");
        page.Reload();

        Assert.Equal(["go " + bootstrap, "go " + bootstrap], _engine.Last.Calls);

        _engine.Last.Say(WebPageStep.Refused, address: null);
        _engine.Last.Say(WebPageStep.Failed, address: null, reason: "aborted");
        page.Reload();

        Assert.Equal(["go " + bootstrap, "go " + bootstrap, "go " + bootstrap], _engine.Last.Calls);
    }
}
