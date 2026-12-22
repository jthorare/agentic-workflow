using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing.Boards;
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
    private sealed class FakeWallSync : IRexWallSync
    {
        public ValueTask<Result<RexWallSyncOutcome>> Sync(RexWallSyncPlan plan, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RexWallSyncOutcome>>(new RexWallSyncOutcome(plan.SessionName, [], [], []));
    }
}
