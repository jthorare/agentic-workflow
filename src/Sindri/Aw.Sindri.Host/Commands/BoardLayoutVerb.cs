using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri board layout &lt;board&gt; [--name N] [--icon I | --clear-icon] [--rename-column C --to N] [--json] [--no-start]' (issue 6105).</summary>
internal sealed class BoardLayoutVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board layout <board> [--name <name>] [--icon <icon> | --clear-icon] [--rename-column <column> --to <name>] [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command || (command.Name is null && command.Icon is null && command.From is null) || (command.From is null) != (command.To is null))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        if (ensureRunning is not null && await ensureRunning(!command.NoStart, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var body = new BoardEndpoints.SetBoardLayoutBody(command.Icon, command.Icon is not null, command.Name, command.From is { } from && command.To is { } to ? new BoardColumnRename(from, to) : null);
        var answer = await client.Post<BoardEndpoints.SetBoardLayoutBody, BoardSettingsResponse>($"/sindri/boards/{Uri.EscapeDataString(board)}/layout", body, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var updated = answer.Value.Value.Board;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"updated {updated.Id.Value}  {updated.Icon}  {updated.Name}\n", 0).ConfigureAwait(false);
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed();
        for (var i = 0; i < args.Length && parsed is not null; i++)
        {
            var word = args[i];
            parsed = word is "--name" or "--icon" or "--rename-column" or "--to" ? Valued(parsed, word, args, ref i) : Alone(parsed, word);
        }

        return parsed;
    }

    private static Parsed? Alone(Parsed parsed, string word) => word switch
    {
        "--json" => parsed with { Json = true },
        "--no-start" => parsed with { NoStart = true },
        "--clear-icon" => parsed.Icon is null ? parsed with { Icon = string.Empty } : null,
        _ => parsed.Board is null && !word.StartsWith("--", StringComparison.Ordinal) ? parsed with { Board = word } : null,
    };

    // why: a flag is never the value of another flag, so '--name --json' is refused and doesn't rename the board to '--json'
    private static Parsed? Valued(Parsed parsed, string flag, string[] args, ref int i)
    {
        if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            return null;
        }

        var value = args[++i];
        if (string.Equals(flag, "--name", StringComparison.Ordinal))
        {
            return parsed.Name is null ? parsed with { Name = value } : null;
        }

        return flag switch
        {
            "--rename-column" => parsed.From is null ? parsed with { From = value } : null,
            "--to" => parsed.To is null ? parsed with { To = value } : null,
            _ => parsed.Icon is null ? parsed with { Icon = value } : null,
        };
    }

    private sealed record Parsed
    {
        public string? Board { get; init; }

        public string? Name { get; init; }

        public string? Icon { get; init; }

        public string? From { get; init; }

        public string? To { get; init; }

        public bool Json { get; init; }

        public bool NoStart { get; init; }
    }
}
