using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The golden of 'GET /sindri/boards/{board}/agents' (issue 7014): the agents a new card can start with, each with why it can't.</summary>
internal static class BoardAgentsScenarios
{
    internal const string Slug = "boards-id-agents";
    internal const string Listed = "listed";

    private static readonly BoardId _board = BoardId.From("brd-golden");

    /// <summary>A host that finds every agent installed and none signed in, whatever this computer has.</summary>
    public static Task<GoldenHost> Start(CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, extra: static services => services.Replace(ServiceDescriptor.Singleton<IStartChecks>(new FakeStartChecks { SignedIn = false })));

    public static async Task<string> Answer(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", DefaultBoard.Columns, Repo: null), "board.created:" + _board.Value, ct);
        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Get($"/sindri/boards/{_board.Value}/agents", ItemScenarios.Human(host)))).Body;
    }
}
