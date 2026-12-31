using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board create &lt;name&gt; [--repo R] [--project K] [--assigned-to-me] [--columns &lt;names&gt;] [--json] [--no-start]' (issue 5044, 6105): a client of POST /sindri/boards. It starts the control plane unless --no-start; inside an agent
/// session it never does. It prints the new board's line as 'board list' does; --json prints the answer. Exit 0 made, 1 not running, 2 refused (a bad name, an unknown repo, SND-BOARD-409).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class BoardCreateVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Name: { } name } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + BoardVerbs.Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = await client.Post<CreateBoardRequest, CreateBoardResponse>(SindriRoutes.BoardRoot, new CreateBoardRequest(name,
            command.Repo, command.Project, command.Mine, command.Columns), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var board = answer.Value.Value.Board;
        var extra = (board.Repo is null ? string.Empty : "  " + board.Repo) + (board.ProjectKey is null ? string.Empty : "  " + board.ProjectKey) + (board.Assignee is null ? string.Empty : "  assigned to me");
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"made {board.Id.Value}  {board.Name}  [{string.Join(" | ", board.Columns)}]{extra}\n", 0).ConfigureAwait(false);
    }

    // one name, and each flag at most once; --repo, --project and --columns take the next word
    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Name: null, Repo: null, Project: null, Json: false, NoStart: false, Mine: false, Columns: null);
        for (var i = 0; i < args.Length && parsed is not null; i++)
        {
            parsed = string.Equals(args[i], "--repo", StringComparison.Ordinal) ? WithRepo(parsed, args, ref i)
                : string.Equals(args[i], "--project", StringComparison.Ordinal) ? WithProject(parsed, args, ref i)
                : string.Equals(args[i], "--columns", StringComparison.Ordinal) ? WithColumns(parsed, args, ref i)
                : With(parsed, args[i]);
        }

        return parsed?.Name is null ? null : parsed;
    }

    // a flag or the name; null when it repeats or isn't one
    private static Parsed? With(Parsed parsed, string word) => word switch
    {
        "--assigned-to-me" when !parsed.Mine => parsed with { Mine = true },
        "--json" when !parsed.Json => parsed with { Json = true },
        "--no-start" when !parsed.NoStart => parsed with { NoStart = true },
        _ when parsed.Name is null && !word.StartsWith("--", StringComparison.Ordinal) => parsed with { Name = word },
        _ => null,
    };

    // '--repo R' once, with R not a flag
    private static Parsed? WithRepo(Parsed parsed, string[] args, ref int i) =>
        parsed.Repo is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? parsed with { Repo = args[++i] } : null;

    // '--project K' once, with K not a flag
    private static Parsed? WithProject(Parsed parsed, string[] args, ref int i) =>
        parsed.Project is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? parsed with { Project = args[++i] } : null;

    // '--columns A,B,...' once, with the list not a flag
    private static Parsed? WithColumns(Parsed parsed, string[] args, ref int i) =>
        parsed.Columns is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? parsed with { Columns = args[++i].Split(',') } : null;

    private sealed record Parsed(string? Name, string? Repo, string? Project, bool Json, bool NoStart, bool Mine, string[]? Columns);
}
