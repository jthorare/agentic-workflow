using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board binding save &lt;board&gt; --column &lt;col&gt; --event &lt;ev&gt; [--workflow &lt;slug&gt;] [--outcome &lt;col&gt;] [--memory &lt;name&gt;]... [--memory-limit &lt;n&gt;] [--clear-memory] [--json] [--no-start]':
/// client of POST /sindri/boards/{board}/bindings.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class BoardBindingVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board binding save <board> --column <col> --event <ev> [--workflow <slug>] [--outcome <column>]"
        + " [--memory <name>]... [--memory-limit <n>] [--clear-memory] [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var body = new BoardEndpoints.SaveBoardBindingBody(
            command.Column,
            command.Event,
            Workflow: command.Workflow,
            OutcomeDestination: command.Outcome,
            MemoryNames: command.Memories is { Count: > 0 } ? command.Memories : command.ClearMemory ? [] : null,
            MemoryLimit: command.MemoryLimit,
            ClearMemoryNames: command.ClearMemory);
        var route = "/sindri/boards/" + Uri.EscapeDataString(command.Board) + "/bindings";
        var answer = await client.Post<BoardEndpoints.SaveBoardBindingBody, BoardBindingResponse>(route, body, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var binding = answer.Value.Value.Binding;
        var memories = binding.MemoryNames is { Count: > 0 } names ? $"  memories=[{string.Join(", ", names)}]" : string.Empty;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"saved {binding.Id.Value}  {binding.Column} ({binding.Event})  r{binding.Revision}{memories}\n"),
                0).ConfigureAwait(false);
    }

    private static Parsed? Parse(string[] args)
    {
        if (args.Length < 2 || !string.Equals(args[0], "save", StringComparison.Ordinal))
        {
            return null;
        }

        var state = new ParseState();
        for (var i = 1; i < args.Length; i++)
        {
            if (!Consume(state, args, ref i))
            {
                return null;
            }
        }

        return state.Board is { } board && state.Column is { } column && state.Event is { } ev
            ? new Parsed(board, column, ev, state.Workflow, state.Outcome, state.Memories, state.MemoryLimit, state.ClearMemory, state.Json, state.NoStart)
            : null;
    }

    private static bool Consume(ParseState state, string[] args, ref int i) =>
        ConsumeValueFlag(state, args, ref i) ?? ConsumeSimpleFlag(state, args[i]);

    private static bool? ConsumeValueFlag(ParseState state, string[] args, ref int i) => args[i] switch
    {
        "--column" => TakeOnce(args, ref i, ref state.Column),
        "--event" => TakeOnce(args, ref i, ref state.Event),
        "--workflow" => TakeOnce(args, ref i, ref state.Workflow),
        "--outcome" => TakeOnce(args, ref i, ref state.Outcome),
        "--memory" => TakeMemory(state, args, ref i),
        "--memory-limit" => TakeMemoryLimit(state, args, ref i),
        _ => null,
    };

    private static bool ConsumeSimpleFlag(ParseState state, string word) => word switch
    {
        "--clear-memory" when !state.ClearMemory => state.ClearMemory = true,
        "--json" when !state.Json => state.Json = true,
        "--no-start" when !state.NoStart => state.NoStart = true,
        _ when state.Board is null && !word.StartsWith("--", StringComparison.Ordinal) => (state.Board = word) is not null,
        _ => false,
    };

    private static bool TakeOnce(string[] args, ref int i, ref string? target)
    {
        if (target is not null || i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        target = args[++i];
        return true;
    }

    private static bool TakeMemory(ParseState state, string[] args, ref int i)
    {
        if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        state.Memories ??= [];
        state.Memories.Add(args[++i]);
        return true;
    }

    private static bool TakeMemoryLimit(ParseState state, string[] args, ref int i)
    {
        if (state.MemoryLimit is not null
            || i + 1 >= args.Length
            || !int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        state.MemoryLimit = parsed;
        i++;
        return true;
    }

    private sealed class ParseState
    {
        public string? Board;
        public string? Column;
        public string? Event;
        public string? Workflow;
        public string? Outcome;
        public List<string>? Memories;
        public int? MemoryLimit;
        public bool ClearMemory;
        public bool Json;
        public bool NoStart;
    }

    private sealed record Parsed(
        string Board,
        string Column,
        string Event,
        string? Workflow,
        string? Outcome,
        IReadOnlyList<string>? Memories,
        int? MemoryLimit,
        bool ClearMemory,
        bool Json,
        bool NoStart);
}
