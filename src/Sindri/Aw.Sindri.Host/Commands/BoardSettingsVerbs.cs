using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board layout &lt;board&gt; [--name N] [--icon I|--clear-icon] [--columns a,b] [--rename old=new] [--json] [--no-start]' and
/// 'sindri board settings &lt;board&gt; --auto-move on|off [--json] [--no-start]' (issue 6105): the two writes the command list names.
/// </summary>
internal sealed class BoardSettingsVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private static readonly string[] _valued = ["--name", "--icon", "--columns", "--rename", "--auto-move"];

    internal async Task<int> Run(string verb, string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var layout = string.Equals(verb, "layout", StringComparison.Ordinal);
        if (Parse(args) is not { Board: { } board } command || !(layout ? command.SaysLayoutOnly : command.SaysAutoMoveOnly))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + BoardVerbs.Usage)).ConfigureAwait(false);
        }

        if (ensureRunning is not null && await ensureRunning(!command.NoStart, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var path = $"/sindri/boards/{Uri.EscapeDataString(board)}/{verb}";
        var answer = layout
            ? await client.Post<BoardEndpoints.SetBoardLayoutBody, BoardSettingsResponse>(path, new BoardEndpoints.SetBoardLayoutBody(command.Icon, command.Icon is not null, command.Columns, command.Renames, command.Name), ct).ConfigureAwait(false)
            : await client.Post<BoardEndpoints.SetBoardSettingsBody, BoardSettingsResponse>(path, new BoardEndpoints.SetBoardSettingsBody(command.AutoMove is true), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var updated = answer.Value.Value.Board;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"updated {updated.Id.Value}  {updated.Name}  [{string.Join(" | ", updated.Columns)}]\n", 0).ConfigureAwait(false);
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed();
        for (var i = 0; i < args.Length && parsed is not null; i++)
        {
            var word = args[i];
            parsed = _valued.Contains(word) ? Valued(parsed, word, args, ref i) : Alone(parsed, word);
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
        return string.Equals(flag, "--auto-move", StringComparison.Ordinal) ? WithAutoMove(parsed, value) : WithText(parsed, flag, value);
    }

    private static Parsed? WithAutoMove(Parsed parsed, string value) =>
        parsed.AutoMove is null && value is "on" or "off" ? parsed with { AutoMove = string.Equals(value, "on", StringComparison.Ordinal) } : null;

    private static Parsed? WithText(Parsed parsed, string flag, string value) => flag switch
    {
        "--name" => parsed.Name is null ? parsed with { Name = value } : null,
        "--icon" => parsed.Icon is null ? parsed with { Icon = value } : null,
        "--columns" => parsed.Columns is null ? parsed with { Columns = [.. value.Split(',', StringSplitOptions.TrimEntries)] } : null,
        _ => WithRename(parsed, value),
    };

    // null when the pair isn't 'old=new' or 'old' is given twice
    private static Parsed? WithRename(Parsed parsed, string pair)
    {
        var eq = pair.IndexOf('=', StringComparison.Ordinal);
        if (eq <= 0 || eq == pair.Length - 1)
        {
            return null;
        }

        var renames = parsed.Renames is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(parsed.Renames, StringComparer.Ordinal);
        return renames.TryAdd(pair[..eq].Trim(), pair[(eq + 1)..].Trim()) ? parsed with { Renames = renames } : null;
    }

    private sealed record Parsed
    {
        public string? Board { get; init; }

        public string? Name { get; init; }

        public string? Icon { get; init; }

        public IReadOnlyList<string>? Columns { get; init; }

        public IReadOnlyDictionary<string, string>? Renames { get; init; }

        public bool? AutoMove { get; init; }

        public bool Json { get; init; }

        public bool NoStart { get; init; }

        private bool SaysLayout => Name is not null || Icon is not null || Columns is not null || Renames is not null;

        public bool SaysLayoutOnly => SaysLayout && AutoMove is null;

        public bool SaysAutoMoveOnly => !SaysLayout && AutoMove is not null;
    }
}
