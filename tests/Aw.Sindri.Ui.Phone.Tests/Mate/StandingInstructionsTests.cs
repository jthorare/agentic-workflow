using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The owner's standing instructions on the phone: nothing is saved unseen, unconfirmed or too long, and typed text is never lost.</summary>
[Lane(TestLane.Unit)]
public sealed class StandingInstructionsTests
{
    private readonly FakeAppLock _owner = new() { Name = "Touch ID" };
    private readonly Dictionary<string, string> _held = new(StringComparer.Ordinal) { [string.Empty] = "Be brief.", ["brd_1"] = string.Empty };
    private readonly List<SetStandingInstructionsBody> _sent = [];
    private Error? _fails;

    [Fact]
    public async Task A_save_is_confirmed_first_and_names_the_text_that_was_read()
    {
        var page = await Open();
        page.Draft = "Be brief. Test first.";
        _owner.Passes = false;
        await page.Save.Run();
        Assert.Empty(_sent);
        Assert.Equal("Be brief. Test first.", page.Draft);

        _owner.Passes = true;
        await page.Save.Run();

        Assert.Equal(new SetStandingInstructionsBody("Be brief. Test first.", Board: null, Mark("Be brief.")), Assert.Single(_sent));
        Assert.False(page.IsDirty);
        page.Draft = "Third.";
        await page.Save.Run();
        Assert.Equal(Mark("Be brief. Test first."), _sent[^1].ExpectedSha256);
    }

    [Fact]
    public async Task Without_a_passcode_nothing_can_be_saved_or_cleared()
    {
        _owner.IsAvailable = false;
        var page = await Open();
        page.Draft = "New.";

        Assert.Equal((false, false), (page.CanSave, page.CanClear));
        Assert.Contains("passcode", page.Check, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3599, false, true)]
    [InlineData(3600, true, true)]
    [InlineData(4000, true, true)]
    [InlineData(4001, true, false)]
    public async Task The_page_warns_near_the_cap_and_refuses_over_it_without_cutting_the_text(int length, bool warns, bool saves)
    {
        var page = await Open();
        page.Draft = new string('a', length);

        Assert.Equal((warns, saves, length), (page.IsLong, page.CanSave, page.Draft.Length));
    }

    [Fact]
    public async Task A_text_that_changed_on_the_computer_is_shown_and_the_typed_one_stays()
    {
        var page = await Open();
        page.Draft = "Mine.";
        _held[string.Empty] = "Theirs.";

        await page.Save.Run();
        Assert.Equal(("Theirs.", "Mine.", "Theirs."), (_held[string.Empty], page.Draft, page.Theirs));
        await page.Save.Run();

        Assert.Equal(("Mine.", null), (_held[string.Empty], page.Theirs));
    }

    [Fact]
    public async Task The_newer_text_can_be_taken_instead()
    {
        var page = await Open();
        page.Draft = "Mine.";
        _held[string.Empty] = "Theirs.";
        await page.Save.Run();

        await page.UseTheirs.Run();

        Assert.Equal(("Theirs.", false, null), (page.Draft, page.IsDirty, page.Problem));
    }

    [Fact]
    public async Task A_save_whose_answer_was_lost_counts_as_saved_at_the_next_try()
    {
        var page = await Open();
        page.Draft = "Mine.";
        _held[string.Empty] = "Mine.";

        await page.Save.Run();

        Assert.Equal((false, null, null), (page.IsDirty, page.Problem, page.Theirs));
        Assert.StartsWith("Saved.", page.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clear_asks_first_and_then_sends_an_empty_text()
    {
        var page = await Open();
        await page.Clear.Run();
        Assert.Equal((true, "Clear the instructions for every agent?"), (page.IsClearing, page.ClearQuestion));
        await page.KeepText.Run();
        await page.ConfirmClear.Run();
        Assert.Empty(_sent);

        await page.Clear.Run();
        await page.ConfirmClear.Run();

        Assert.Equal(string.Empty, Assert.Single(_sent).Text);
        Assert.Equal((true, false), (page.IsUnset, page.IsClearing));
    }

    [Fact]
    public async Task A_clear_of_a_text_that_changed_meanwhile_clears_nothing()
    {
        var page = await Open();
        _held[string.Empty] = "Theirs.";
        await page.Clear.Run();

        await page.ConfirmClear.Run();

        Assert.Equal(("Theirs.", "Theirs."), (_held[string.Empty], page.Draft));
        Assert.Contains("nothing was cleared", page.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Typed_text_stays_through_a_lost_link_and_another_board()
    {
        var page = await Open();
        page.Draft = "Mine.";
        _fails = SindriUiErrors.Unreachable.With("the link dropped");
        await page.Save.Run();
        await page.Reload.Run();
        Assert.Equal(("Mine.", "Be brief."), (page.Draft, _held[string.Empty]));

        _fails = null;
        page.Scopes.Single(static s => string.Equals(s.Label, "Shop", StringComparison.Ordinal)).Open.Execute(parameter: null);
        await page.Reload.Fresh();
        Assert.Equal(("Shop", string.Empty, true), (page.Scope, page.Draft, page.IsUnset));
        page.Scopes[0].Open.Execute(parameter: null);
        await page.Reload.Fresh();

        Assert.Equal(("Every agent", "Mine."), (page.Scope, page.Draft));
    }

    [Fact]
    public async Task Leaving_with_typed_text_asks_and_throws_it_away_only_on_a_yes()
    {
        var ports = Ports();
        using var mate = new PhoneMateViewModel(Never, Never, Never, static _ => throw new NotSupportedException("No terminal here."), ports.Clock);
        using var asks = new MateAsksViewModel(ports);
        var sheet = new MateOrchestratorViewModel(ports, mate, asks);
        await sheet.OpenInstructions.Run();
        await sheet.Instructions.Reload.Fresh();
        sheet.Instructions.Draft = "Mine.";

        await sheet.Back.Run();
        Assert.Equal((MatePage.Instructions, true), (sheet.Page, sheet.IsLeaving));
        await sheet.KeepEditing.Run();
        Assert.Equal((false, "Mine."), (sheet.IsLeaving, sheet.Instructions.Draft));
        Assert.False(sheet.Leave(MatePage.None));
        await sheet.Discard.Run();

        Assert.Equal((MatePage.None, "Be brief."), (sheet.Page, sheet.Instructions.Draft));
    }

    private static Task<Result<MateStatusView>> Never(CancellationToken cancellationToken) => new TaskCompletionSource<Result<MateStatusView>>().Task;

    private static string Mark(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    private async Task<StandingInstructionsViewModel> Open()
    {
        var page = new StandingInstructionsViewModel(Ports());
        await page.Reload.Run();
        return page;
    }

    private MatePorts Ports() => SampleMatePorts.Of(new FakeTimeProvider(KnownInstants.Epoch), _owner) with
    {
        Boards = static _ => SampleMatePorts.Answer(new BoardsView([new("brd_1", "Shop", Columns: null)])),
        ReadInstructions = (board, _) =>
        {
            var (all, own) = (_held[string.Empty], board is null ? string.Empty : _held[board]);
            return _fails is { } down ? Task.FromResult<Result<StandingInstructionsView>>(down) : SampleMatePorts.Answer(new StandingInstructionsView(all, own, Mark(all), Mark(own)));
        },
        SaveInstructions = (body, _) => Task.FromResult(Store(body)),
    };

    private Result<SetStandingInstructionsResult> Store(SetStandingInstructionsBody body)
    {
        if (_fails is { } down)
        {
            return down;
        }

        var key = body.Board ?? string.Empty;
        if (body.ExpectedSha256 is { } expected && !string.Equals(expected, Mark(_held[key]), StringComparison.Ordinal))
        {
            return new Error("SND-INST-409", ErrorKind.Conflict, "changed");
        }

        _sent.Add(body);
        _held[key] = body.Text;
        return new SetStandingInstructionsResult(body.Board, body.Text.Length);
    }
}
