using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Quota;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>The sheet of an agent at the daily budget (issue 5696): one launch at a time, each with its own time, and never over another sheet.</summary>
[Lane(TestLane.Unit)]
public sealed class ExtraUsageSheetViewModelTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:1");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly ExtraUsageSheetViewModel _sheet;

    public ExtraUsageSheetViewModelTests()
    {
        _sheet = new ExtraUsageSheetViewModel(_server, static () => _url, _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sheet.Dispose();

    private static ExtraUsageView Ask(string launch, string name, long needed = 420_000, string? locked = null) =>
        new(launch, "claude-code/" + launch, name, ExtraUsageView.Asking, needed, MaxMicroUsd: null, A.Noon, A.Noon.AddMinutes(5), locked);

    private async Task Show(params ExtraUsageView[] asks)
    {
        _server.ExtraUsageAsks.AddRange(asks);
        await _sheet.Refresh(_url, Token);
    }

    [Fact]
    public async Task A_waiting_agent_shows_what_it_needs_and_when_it_pauses()
    {
        await Show(Ask("one", "Fix login"), Ask("two", "Docs"));

        Assert.True(_sheet.IsShown);
        Assert.Contains("Fix login", _sheet.NeedsText, StringComparison.Ordinal);
        Assert.Contains("$0.42", _sheet.NeedsText, StringComparison.Ordinal);
        Assert.EndsWith("5:00", _sheet.StateText, StringComparison.Ordinal);
        Assert.Equal(("0.42", "1 more agent waits"), (_sheet.MaxText, _sheet.MoreText));

        _clock.Advance(TimeSpan.FromSeconds(28));

        Assert.EndsWith("4:32", _sheet.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_goes_to_its_launch_and_the_next_agent_shows()
    {
        await Show(Ask("one", "Fix login"), Ask("two", "Docs"));

        await _sheet.Answer(ExtraUsageDecisionBody.Pause, Token);

        Assert.Equal(new ExtraUsageDecisionBody("one", ExtraUsageDecisionBody.Pause), Assert.Single(_server.ExtraUsageDecisions));
        Assert.Contains("Docs", _sheet.NeedsText, StringComparison.Ordinal);
        await _sheet.Answer(ExtraUsageDecisionBody.Fallback, Token);
        Assert.False(_sheet.IsShown);
    }

    [Fact]
    public async Task An_approval_sends_the_typed_amount_and_a_refresh_keeps_it()
    {
        await Show(Ask("one", "Fix login"));
        _sheet.MaxText = "1.5";
        await _sheet.Refresh(_url, Token);

        await _sheet.Answer(ExtraUsageDecisionBody.Approve, Token);

        Assert.Equal(1_500_000, Assert.Single(_server.ExtraUsageDecisions).MaxMicroUsd);
    }

    [Theory]
    [InlineData("")]
    [InlineData("much")]
    [InlineData("-1")]
    [InlineData("0")]
    public async Task An_amount_that_is_no_price_is_not_sent(string typed)
    {
        await Show(Ask("one", "Fix login"));
        _sheet.MaxText = typed;

        await _sheet.Answer(ExtraUsageDecisionBody.Approve, Token);

        Assert.Empty(_server.ExtraUsageDecisions);
        Assert.NotEmpty(_sheet.Error);
    }

    [Fact]
    public async Task A_refused_answer_keeps_the_sheet_and_says_why()
    {
        await Show(Ask("one", "Fix login"));
        _server.ExtraUsageError = new Error("SND-CLI-003", ErrorKind.Invalid, "The request can cost up to 0.42 USD");

        await _sheet.Answer(ExtraUsageDecisionBody.Approve, Token);

        Assert.Equal((true, "The request can cost up to 0.42 USD"), (_sheet.IsShown, _sheet.Error));
    }

    [Fact]
    public async Task An_ask_that_ran_out_leaves_and_a_chip_still_opens_it()
    {
        await Show(Ask("one", "Fix login"));
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.False(_sheet.IsShown);
        var focus = 0;
        _sheet.FocusRequested += (_, _) => focus++;

        _sheet.Open("one");

        Assert.Equal((true, 1), (_sheet.IsShown, focus));
        Assert.StartsWith("Nobody answered", _sheet.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_closed_sheet_stays_closed_for_the_same_ask_and_comes_back_for_a_new_one()
    {
        await Show(Ask("one", "Fix login"));
        _sheet.Close();
        await _sheet.Refresh(_url, Token);
        Assert.False(_sheet.IsShown);

        _server.ExtraUsageAsks[0] = _server.ExtraUsageAsks[0] with { AskedAt = A.Noon.AddMinutes(1), ExpiresAt = A.Noon.AddMinutes(6) };
        await _sheet.Refresh(_url, Token);

        Assert.True(_sheet.IsShown);
    }

    [Fact]
    public async Task It_waits_while_another_sheet_is_open()
    {
        _sheet.SetCovered(covered: true);
        await Show(Ask("one", "Fix login"));
        Assert.False(_sheet.IsShown);

        _sheet.SetCovered(covered: false);

        Assert.True(_sheet.IsShown);
    }

    [Fact]
    public async Task A_launch_that_cant_switch_says_why()
    {
        await Show(Ask("one", "Fix login", locked: "A skill step's agent can't be switched here."));

        Assert.Equal((false, "A skill step's agent can't be switched here."), (_sheet.CanFallback, _sheet.FallbackNote));
    }
}
