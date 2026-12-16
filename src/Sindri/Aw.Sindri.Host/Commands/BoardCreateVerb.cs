using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.CreateBoard;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board create &lt;name&gt; [--repo R] [--json] [--no-start]' (issue 5044): a client of POST /sindri/boards. It starts the control plane unless --no-start; inside an agent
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
        if (Parse(args) is not { } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + BoardVerbs.Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = await client.Post<CreateBoardRequest, CreateBoardResponse>("/sindri/boards", new CreateBoardRequest(command.Name, command.Repo), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var board = answer.Value.Value.Board;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"made {board.Id.Value}  {board.Name}  [{string.Join(" | ", board.Columns)}]{(board.Repo is null ? string.Empty : "  " + board.Repo)}\n", 0).ConfigureAwait(false);
    }

    // one name, and each flag at most once; --repo takes the next word
    private static Parsed? Parse(string[] args)
    {
        string? name = null;
        string? repo = null;
        var (json, noStart) = (false, false);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json" when !json:
                    json = true;
                    break;
                case "--no-start" when !noStart:
                    noStart = true;
                    break;
                case "--repo" when repo is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal):
                    repo = args[++i];
                    break;
                case var word when name is null && !word.StartsWith("--", StringComparison.Ordinal):
                    name = word;
                    break;
                default:
                    return null;
            }
        }

        return name is null ? null : new Parsed(name, repo, json, noStart);
    }

    private sealed record Parsed(string Name, string? Repo, bool Json, bool NoStart);
}
