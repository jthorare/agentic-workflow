using Aw.Kernel.Telemetry;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.WaitingNotice;

/// <summary>The look that serve's host runs enters no caller, so what reads the asking agents must need none. Over serve's own container, with the views and the sessions of a test.</summary>
[Lane(TestLane.Unit)]
public sealed class WaitingNoticeServeTests : IDisposable
{
    private readonly string _stateRoot = Directory.CreateTempSubdirectory("aw-sindri-waiting-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_stateRoot, recursive: true);

    [Fact]
    public async Task The_asking_agents_on_cards_are_read_with_no_caller()
    {
        var views = new ViewsHarness();
        var board = BoardId.From("brd-1");
        var card = BoardCardId.From("crd-1");
        await views.Fold(EventTypes.BoardCreated, new BoardCreated(board, "Atlas", ["To Do", "Done"], Repo: null));
        await views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, board, "To Do", "Print the delivery list", IssueKey: null, PrimaryPr: null));
        await views.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("ses_1"), ProjectId: null, IssueKey: null, PrimaryPr: null, card));
        var since = views.Slice.Clock.GetUtcNow();
        views.Slice.Clock.Advance(TimeSpan.FromSeconds(20));
        var now = views.Slice.Clock.GetUtcNow();
        var sessions = new InMemorySessionSnapshot();
        sessions.Publish(new SessionSnapshot([new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("ses_1")), 1, 1, SessionState.Asking, StateSource.Hook, since)], [], [], now));
        var services = Composition.Compose(new ServiceCollection(), name => name == "AW_STATE_DIR" ? _stateRoot : null, views.Slice.Clock)
            .AddSingleton<IViewReader>(views.Views)
            .AddSingleton<ISessionSnapshot>(sessions);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();
        await using var scope = provider.CreateAsyncScope();

        var due = await scope.ServiceProvider.GetRequiredService<IAskingCards>().Due(now, Token);

        Assert.True(due.IsSuccess, due.IsError ? due.Error.ToString() : null);
        Assert.Equal(card, Assert.Single(due.Value).Card.Card);
    }
}
