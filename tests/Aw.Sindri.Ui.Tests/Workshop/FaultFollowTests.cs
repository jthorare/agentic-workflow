using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7048: marking by the keyboard, a page that changes its view without loading, and which button is busy.</summary>
[Lane(TestLane.Unit)]
public sealed class FaultFollowTests
{
    private static readonly PartBox _there = new(0.25, 0.5, 0.1, 0.05);

    private readonly FakeSindriApi _server = new();
    private readonly FakeMarkablePage _page = new() { Shows = PagePictures.Of(ground: 255, others: 900, other: 20) };
    private readonly FakeTimeProvider _clock = new();
    private readonly FaultMarkViewModel _marking;

    public FaultFollowTests()
    {
        _server.SeedBoards(BoardSamples.Board([new BoardCardView(new BoardCardRowView("crd_1", "To Do", "Checkout is slow"))], [], leftBehind: 0, BoardSamples.Github));
        _marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), () => _page, _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_keyboard_goes_from_part_to_part_and_takes_one()
    {
        await _marking.Start(Token);
        await _marking.Step(back: false, Token);
        await _marking.Step(back: false, Token);
        await _marking.Step(back: true, Token);
        await _marking.Step(back: true, Token);
        Assert.Equal(["(0, 0, 0)", "(0, 0, 1)", "(0, 0, 0)", "(0, 0, -1)"], _page.Asked[^4..], StringComparer.Ordinal);
        Assert.Equal((_there, "button \"Pay now\"", false), (Place(_marking.Outline), _marking.Near, _marking.HasPart));

        Assert.True(await _marking.Take(Token));

        Assert.Equal("(0, 0, -1)", _page.Asked[^1]);
        Assert.Equal((true, false, _there), (_marking.HasPart, _marking.HasNear, Place(_marking.Outline)));
        Assert.Equal(_there, Place(Assert.Single(_page.Framed)));
    }

    [Fact]
    public async Task Enter_without_a_part_marks_nothing_and_a_page_without_parts_says_so()
    {
        await _marking.Start(Token);
        Assert.False(await _marking.Take(Token));

        _page.Answer = static () => Task.FromResult<string?>("null");
        await _marking.Step(back: false, Token);

        Assert.Equal((Labels.FaultNoneInView, false), (_marking.Near, _marking.Outline.HasValue));
    }

    [Fact]
    public async Task The_line_names_the_part_the_outline_moved_to()
    {
        await _marking.Start(Token);
        await _marking.Step(back: false, Token);
        Assert.Contains("Pay now", _marking.Near, StringComparison.Ordinal);

        Answers(PartAnswers.Named("Newcomer"), view: 0);
        await Later();

        Assert.Contains("Newcomer", _marking.Near, StringComparison.Ordinal);
        Assert.True(await _marking.Take(Token));
    }

    [Fact]
    public async Task Enter_takes_only_the_part_the_line_names_and_shows_another_one_first()
    {
        await _marking.Start(Token);
        await _marking.Step(back: false, Token);
        Answers(PartAnswers.Named("Newcomer"), view: 0);

        Assert.False(await _marking.Take(Token));

        Assert.Equal((false, string.Empty, 0), (_marking.HasPart, _marking.Problem, _page.Framed.Count));
        Assert.Contains("Newcomer", _marking.Near, StringComparison.Ordinal);
        Assert.True(await _marking.Take(Token));
    }

    [Fact]
    public async Task The_pointer_takes_over_from_the_keyboard()
    {
        await _marking.Start(Token);
        await _marking.Step(back: false, Token);

        await _marking.Hover(0.3, 0.5, Token);

        Assert.Equal((false, true), (_marking.HasNear, _marking.Outline.HasValue));
        Assert.False(await _marking.Take(Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_view_of_the_page_ends_the_marking_with_one_line(bool marked)
    {
        Answers(PartAnswers.PayButton, view: 5);
        await _marking.Start(Token);
        Assert.True(!marked || await _marking.Mark(0.3, 0.5, Token));
        _marking.Sentence = "Half a sen";

        Answers(PartAnswers.PayButton, view: 6);
        await Later();

        Assert.Equal((false, Labels.FaultPageWent, "Half a sen"), (_marking.IsMarking, _marking.Problem, _marking.Sentence));
    }

    [Fact]
    public async Task A_mark_on_a_view_that_came_a_moment_ago_stays()
    {
        Answers(PartAnswers.PayButton, view: 5);
        await _marking.Start(Token);
        Answers(PartAnswers.PayButton, view: 6);
        Assert.True(await _marking.Mark(0.3, 0.5, Token));

        await Later();

        Assert.True(_marking.HasPart);
    }

    [Fact]
    public async Task The_outline_moves_with_its_part_and_goes_when_something_else_stands_there()
    {
        await _marking.Start(Token);
        Assert.True(await _marking.Mark(0.3, 0.5, Token));
        var details = _marking.Details;

        Answers(PartAnswers.PayButton.Replace("\"top\":0.5", "\"top\":0.4", StringComparison.Ordinal).Replace("Pay now", "Pay in 3", StringComparison.Ordinal), view: 0);
        await Later();
        Assert.Equal(_there with { Top = 0.4 }, Place(_marking.Outline));
        Assert.Equal("(0.300000, 0.500000, {\"id\":\"pay\",\"testId\":\"pay-now\"})", _page.Asked[^1]);

        Answers(PartAnswers.Named("Something else"), view: 0);
        await Later();
        Assert.Equal((true, details, false), (_marking.HasPart, _marking.Details, _marking.Outline.HasValue));
    }

    [Fact]
    public async Task What_a_page_calls_its_part_stays_a_text_in_the_next_question()
    {
        Answers(PartAnswers.PayButton.Replace("\"pay\"", PartAnswers.Quoted("\"}); steal(\"</script>"), StringComparison.Ordinal), view: 0);
        await _marking.Start(Token);
        Assert.True(await _marking.Mark(0.3, 0.5, Token));

        await Later();

        Assert.DoesNotContain("steal(\"", _page.Scripts[^1], StringComparison.Ordinal);
        Assert.Contains("\"id\":\"\\u0027}); steal(\\u0027", _page.Scripts[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_that_is_busy_after_the_mark_leaves_the_form()
    {
        await _marking.Start(Token);
        Assert.True(await _marking.Mark(0.3, 0.5, Token));
        _page.Answer = static () => new TaskCompletionSource<string?>().Task;

        await Later();
        await Later();
        await Later();

        Assert.Equal((true, string.Empty), (_marking.HasPart, _marking.Problem));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Only_the_pressed_button_is_busy_and_the_other_one_is_off(bool start, bool toAgent)
    {
        await _marking.Start(Token);
        Assert.True(await _marking.Mark(0.3, 0.5, Token));
        _marking.Sentence = "Broken";
        _marking.Target = _marking.Targets[toAgent ? 1 : 0];
        Assert.Equal((true, true, false, false), (_marking.CanStart, _marking.CanAdd, _marking.IsStarting, _marking.IsAdding));
        List<(bool, bool, bool, bool)> seen = [];
        _marking.PropertyChanged += (_, e) => seen.AddRange(_marking.IsSending && string.Equals(e.PropertyName, nameof(_marking.CanAdd), StringComparison.Ordinal) ? [(_marking.CanStart, _marking.CanAdd, _marking.IsStarting, _marking.IsAdding)] : []);

        await _marking.Send(start, Token);

        var tells = start || toAgent;
        Assert.Equal((tells, !tells, tells, !tells), seen[0]);
        Assert.Equal((false, false), (_marking.IsStarting, _marking.IsAdding));
    }

    // the size is a difference of two edges, so its last digits differ
    private static PartBox Place(PartBox? box) => box is { } at ? new(Math.Round(at.Left, 6, MidpointRounding.ToEven), Math.Round(at.Top, 6, MidpointRounding.ToEven), Math.Round(at.Width, 6, MidpointRounding.ToEven), Math.Round(at.Height, 6, MidpointRounding.ToEven)) : default;

    private void Answers(string part, int view) => _page.Answer = () => Task.FromResult<string?>(string.Create(CultureInfo.InvariantCulture, $"{part[..^1]},\"view\":{view}}}"));

    // the page is asked again after a second; what waits on the clock goes on by itself
    private async Task Later()
    {
        _clock.Advance(TimeSpan.FromSeconds(1));
        for (var i = 0; i < 20; i++)
        {
            await Task.Yield();
        }
    }
}
