using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Instructions;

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

        var down = ensureRunning is null ? null : await ensureRunning(!line.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        return line.Set ? await Set(line, ct).ConfigureAwait(false) : await Show(line, ct).ConfigureAwait(false);
    }

    /// <summary>Parses the words after 'sindri instructions', or null when they are not one of the two forms.</summary>
    internal static InstructionsLine? Parse(string[] words)
    {
        if (words is not ["show" or "set", ..])
        {
            return null;
        }

        InstructionsLine? line = new(Set: string.Equals(words[0], "set", StringComparison.Ordinal), Board: null, Text: null, Stdin: false, Json: false, NoStart: false);
        var at = 1;
        while (at < words.Length && line is not null)
        {
            var next = at + 1 < words.Length ? words[at + 1] : null;
            var (read, took) = Word(line, words[at], next);
            line = read;
            at += took;
        }

        // 'set' takes exactly one source of text, 'show' none
        return line is not null && (line.Text is not null ? 1 : 0) + (line.Stdin ? 1 : 0) == (line.Set ? 1 : 0) ? line : null;
    }

    private static (InstructionsLine? Line, int Took) Word(InstructionsLine line, string word, string? next) => word switch
    {
        "--board" when line.Board is null && next is not null => (line with { Board = next }, 2),
        "--text" when line.Text is null && next is not null => (line with { Text = next }, 2),
        "--stdin" when !line.Stdin => (line with { Stdin = true }, 1),
        "--json" when !line.Json => (line with { Json = true }, 1),
        "--no-start" when !line.NoStart => (line with { NoStart = true }, 1),
        _ => (null, 1),
    };

    private async Task<int> Set(InstructionsLine line, CancellationToken ct)
    {
        var text = line.Stdin ? await input.ReadToEndAsync(ct).ConfigureAwait(false) : line.Text!;   // why: Parse takes 'set' only with one source of text
        var answer = await client.Post<SetStandingInstructionsRequest, SetStandingInstructionsResponse>("/sindri/instructions", new SetStandingInstructionsRequest(text, line.Board), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        if (line.Json)
        {
            return await output.Raw(answer.Value.Body, 0).ConfigureAwait(false);
        }

        var whose = line.Board is null ? "every agent" : "board " + line.Board;
        var said = answer.Value.Value.Characters == 0 ? "removed the standing instructions" : "saved the standing instructions";
        return await output.Text($"{said} for {whose}\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Show(InstructionsLine line, CancellationToken ct)
    {
        var path = line.Board is null ? "/sindri/instructions" : "/sindri/instructions?board=" + Uri.EscapeDataString(line.Board);
        var answer = await client.Get<GetStandingInstructionsResponse>(path, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var texts = answer.Value.Value;
        return line.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Section("every agent", texts.All) + (line.Board is null ? string.Empty : Section("board " + line.Board, texts.Board)), 0).ConfigureAwait(false);
    }

    private static string Section(string whose, string text) => text.Length == 0 ? $"For {whose}: none\n" : $"For {whose}:\n{text}\n";
}
