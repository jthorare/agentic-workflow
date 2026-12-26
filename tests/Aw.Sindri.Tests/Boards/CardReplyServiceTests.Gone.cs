using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card whose agent ended without a conversation: Claude Code was closed before it wrote one, so there is nothing to resume.</summary>
public sealed partial class CardReplyServiceTests
{
    private static SandboxSummary Sandboxed { get; } = new(SandboxMechanism.Bubblewrap, "9f2c0a41d8e6", ["/work"], ["model"], NetworkMode.Enforce, InnerState.On,
        new SandboxLimitsSummary("12GiB", "400%", 2048), new SandboxCredentialsSummary(GithubCredentials.None), ModelLoginSource.OwnerCopy);

    [Fact]
    public async Task An_agent_that_ended_before_its_first_turn_is_replaced_not_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = first.Transcripts.Without(EndedConversation);

        var seat = (await first.Seat()).Value;
        var told = await waker.Handle(Wake(Second, text: Typed), Token);

        Assert.Equal(("ended", "wake", false), (seat.State, seat.Route, seat.Resumable));
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var next = (await Requests(w))[1];
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, asked.Item), (next.Mode, next.Item));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);
        _ = Assert.Single(await Items(w));
    }

    [Fact]
    public async Task After_a_resume_that_found_no_conversation_the_next_press_starts_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });
        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var next = (await Requests(w))[2];
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, asked.Item), (next.Mode, next.Item));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);   // the text the resume was kept for never arrived
    }

    [Fact]
    public async Task A_sandboxed_launch_is_resumed_because_where_it_wrote_is_not_read()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Sandbox = Sandboxed });
        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }
}
