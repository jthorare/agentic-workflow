using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// HTTP route guard tests for POST /sindri/boards/{board}/wall on a real loopback GoldenHost (boards spec PR 12):
/// proves owner-only authorization (SND-AUTH-002 for a session caller), invalid board-id refusal (-S), and owner execution.
/// </summary>
public sealed class BoardWallRouteTests
{
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Post_board_wall_refuses_session_and_invalid_id_and_authorizes_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: static services =>
            services.Replace(ServiceDescriptor.Singleton<IRexWallSync>(new FakeWallSync())));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        var created = await host.Http.Ask(Post("/sindri/boards", """{"name":"Wall Route"}""", Human(host.Token.Value)));
        Assert.Equal(HttpStatusCode.OK, created.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var doc = JsonDocument.Parse(created.Body);
        var boardId = doc.RootElement.GetProperty("board").GetProperty("id").GetString();

        var sessionDenied = await host.Http.Ask(Post($"/sindri/boards/{boardId}/wall", """{"rebuild":false}""", []));
        Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.AuthRefused.Code), (sessionDenied.Status, sessionDenied.Code));
        await ViewScenarios.CatchUp(host, ct);

        var badId = await host.Http.Ask(Post("/sindri/boards/-S/wall", """{"rebuild":false}""", Human(host.Token.Value)));
        Assert.Equal((HttpStatusCode.BadRequest, SindriErrors.InvalidInput.Code), (badId.Status, badId.Code));
        await ViewScenarios.CatchUp(host, ct);

        var ownerAnswer = await host.Http.Ask(Post($"/sindri/boards/{boardId}/wall", """{"rebuild":false}""", Human(host.Token.Value)));
        Assert.Equal(HttpStatusCode.OK, ownerAnswer.Status);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Post_board_wall_restore_refuses_session_and_invalid_id_and_authorizes_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: static services =>
            services.Replace(ServiceDescriptor.Singleton<IRexWallRestore>(new FakeWallRestore())));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        var sessionDenied = await host.Http.Ask(Post("/sindri/boards/brd_1/wall/restore", "{}", []));
        Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.AuthRefused.Code), (sessionDenied.Status, sessionDenied.Code));

        var badId = await host.Http.Ask(Post("/sindri/boards/-S/wall/restore", "{}", Human(host.Token.Value)));
        Assert.Equal((HttpStatusCode.BadRequest, SindriErrors.InvalidInput.Code), (badId.Status, badId.Code));

        var ownerAnswer = await host.Http.Ask(Post("/sindri/boards/brd_1/wall/restore", "{}", Human(host.Token.Value)));
        Assert.Equal(HttpStatusCode.OK, ownerAnswer.Status);
        using var body = JsonDocument.Parse(ownerAnswer.Body);
        Assert.Equal(0, body.RootElement.GetProperty("restored").GetArrayLength());
    }

    private sealed class FakeWallRestore : IRexWallRestore
    {
        public ValueTask<Result<RexWallRestoreOutcome>> Restore(IReadOnlyList<RexWallMove> moves, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RexWallRestoreOutcome>>(new RexWallRestoreOutcome(moves, []));
    }

    private sealed class FakeWallSync : IRexWallSync
    {
        public ValueTask<Result<RexWallSyncOutcome>> Sync(RexWallSyncPlan plan, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RexWallSyncOutcome>>(new RexWallSyncOutcome(plan.SessionName, [], [], []));
    }
}
