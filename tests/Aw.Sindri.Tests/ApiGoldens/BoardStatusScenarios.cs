using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The goldens of 'GET /sindri/boards/{board}': each stored card carries its status (seam A), and the board of a repo whose pull requests Sindri skips says why (issue 6876).</summary>
internal static class BoardStatusScenarios
{
    internal const string Slug = "boards-id";
    internal const string Composed = "composed";

    internal const string Skipped = "pulls-skipped";

    private const string SkippedProfile = GoldenHost.ProfileYaml + "workflow:\n  forge:\n    adapter: file\n    hosts: [other.test]\nrepos:\n  - name: widgets\n    path: /work/widgets\n";

    private static readonly BoardId _board = BoardId.From("brd-golden");

    /// <summary>A host whose profile's one repo was cloned from a host the forge does not list.</summary>
    public static Task<GoldenHost> StartSkipped(CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, SkippedProfile, extra: static services => services.Replace(ServiceDescriptor.Singleton<IRepoOrigins>(new Origins())));

    public static async Task<string> AnswerSkipped(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", ["To Do", "Done"], "acme/widgets"), "board.created:" + _board.Value, ct);
        await Card(host, "crd-idle", "To Do", "Waits for its pull request", ct);
        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Get($"/sindri/boards/{_board.Value}", ItemScenarios.Human(host)))).Body;
    }

    public static async Task<string> Answer(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", ["To Do", "Done", "Shipped"], Repo: null), "board.created:" + _board.Value, ct);
        await Card(host, "crd-idle", "To Do", "Nothing runs here", ct);
        await Card(host, "crd-done", "Done", "Finished", ct);
        await Card(host, "crd-shipped", "Shipped", "Out", ct);
        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Get($"/sindri/boards/{_board.Value}", ItemScenarios.Human(host)))).Body;
    }

    private static Task Card(GoldenHost host, string id, string column, string title, CancellationToken ct) =>
        ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(id), _board, column, title, IssueKey: null, PrimaryPr: null), "board.card.added:" + id, ct);

    private sealed class Origins : IRepoOrigins
    {
        public PullRepo? Of(string path) => new("forge.test", "acme", "widgets");
    }
}
