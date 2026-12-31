using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri instructions show|set': client of GET and POST /sindri/instructions. Only the owner's 'set' is taken.</summary>
internal sealed class InstructionsVerbs(ControlPlaneClient client, Output output, TextReader input, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "usage: sindri instructions show [--board <id>] [--json] | instructions set [--board <id>] (--text <text> | --stdin) [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!line.Has("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        return string.Equals(line.Words[0], "set", StringComparison.Ordinal) ? await Set(line, ct).ConfigureAwait(false) : await Show(line, ct).ConfigureAwait(false);
    }

    /// <summary>Parses the words after 'sindri instructions', or null when they are not one of the two forms.</summary>
    internal static BoardCardArgs? Parse(string[] words)
    {
        if (BoardCardArgs.Parse(words) is not { Words: ["show" or "set"] } line)
        {
            return null;
        }

        var isSet = string.Equals(line.Words[0], "set", StringComparison.Ordinal);
        if (isSet)
        {
            return line.Only("--board", "--text", "--stdin", "--json", "--no-start")
                && (line.Value("--text") is not null) != line.Has("--stdin")
                ? line
                : null;
        }

        return line.Only("--board", "--json", "--no-start") ? line : null;
    }

    private async Task<int> Set(BoardCardArgs line, CancellationToken ct)
    {
        var board = line.Value("--board");
        var text = line.Has("--stdin") ? await input.ReadToEndAsync(ct).ConfigureAwait(false) : line.Value("--text")!;   // why: Parse takes 'set' only with one source of text
        var answer = await client.Post<SetStandingInstructionsRequest, SetStandingInstructionsResponse>(SindriRoutes.BoardInstructions,
            new SetStandingInstructionsRequest(text, board), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        if (line.Has("--json"))
        {
            return await output.Raw(answer.Value.Body, 0).ConfigureAwait(false);
        }

        var whose = board is null ? "every agent" : "board " + board;
        var said = answer.Value.Value.Characters == 0 ? "removed the standing instructions" : "saved the standing instructions";
        return await output.Text($"{said} for {whose}\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Show(BoardCardArgs line, CancellationToken ct)
    {
        var board = line.Value("--board");
        var path = board is null ? SindriRoutes.BoardInstructions : "/sindri/instructions?board=" + Uri.EscapeDataString(board);
        var answer = await client.Get<GetStandingInstructionsResponse>(path, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var texts = answer.Value.Value;
        return line.Has("--json")
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Section("every agent", texts.All) + (board is null ? string.Empty : Section("board " + board, texts.Board)), 0).ConfigureAwait(false);
    }

    private static string Section(string whose, string text) => text.Length == 0 ? $"For {whose}: none\n" : $"For {whose}:\n{text}\n";
}
