using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A lost agent whose last scan had a slow read (macOS lsof).</summary>
public sealed partial class CardReplyServiceTests
{
    // the row of a busy Mac: lsof is late in every pass, and every session in the list has its name anyway
    [Fact]
    public async Task A_lost_agent_is_proven_gone_while_only_a_harmless_read_is_late()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Lost) with { Id = asked.Launch, Item = asked.Item });
        first.Broken(SessionProblems.LateSince("open-files", KnownInstants.Epoch) with { HidesNoSession = true });

        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(2, (await Requests(w)).Count);
    }
}
