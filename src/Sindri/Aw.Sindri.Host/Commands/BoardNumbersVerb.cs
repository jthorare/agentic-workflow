using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using BoardNumbers = Aw.Sindri.Contracts.Boards.Http.BoardNumbers;
using BoardWait = Aw.Sindri.Contracts.Boards.Http.BoardWait;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board numbers &lt;board&gt;': the client of GET /sindri/boards/{board}/numbers. '--public' prints numbers only, safe to post: no board name, card title or
/// workflow name, in the text and in '--json'.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where it writes.</param>
/// <param name="ensureRunning">Starts the control plane or names why not; null: never start it.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; when it is not, names are fenced unless --no-fence.</param>
internal sealed class BoardNumbersVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning, Func<bool>? stdoutIsTerminal)
{
    internal const string Usage = "board numbers <board> [--since 7d|<date>|<time>] [--public] [--json] [--fence | --no-fence] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (Parse(args) is not { } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = await client.GetView<GetBoardNumbersResponse>(Route(command), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Text(answer.Value.Value) + "\n", 0).ConfigureAwait(false);
    }

    private string Route(Parsed command)
    {
        var fenced = command.Fence ?? !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        return "/sindri/boards/" + Uri.EscapeDataString(command.Board) + "/numbers?since=" + Uri.EscapeDataString(command.Since)
            + (command.Public ? "&public=1" : string.Empty) + (fenced && !command.Public ? "&fence=1" : string.Empty);
    }

    internal static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(string.Empty, "7d", Public: false, Json: false, NoStart: false, Fence: null);
        for (var i = 0; i < args.Length && parsed is not null; i++)
        {
            parsed = args[i] switch
            {
                "--since" when i + 1 < args.Length => parsed with { Since = args[++i] },
                "--public" => parsed with { Public = true },
                "--json" => parsed with { Json = true },
                "--no-start" => parsed with { NoStart = true },
                "--fence" => parsed with { Fence = true },
                "--no-fence" => parsed with { Fence = false },
                var word when parsed.Board.Length == 0 && !word.StartsWith('-') => parsed with { Board = word },
                _ => null,
            };
        }

        return parsed is { Board.Length: > 0 } ? parsed : null;
    }

    internal static string Text(GetBoardNumbersResponse read)
    {
        var numbers = read.Numbers;
        var text = new StringBuilder(read.Board is null ? "Board numbers" : "Board numbers: " + read.Board);
        _ = text.Append(CultureInfo.InvariantCulture, $", {read.Since.UtcDateTime:yyyy-MM-dd HH:mm} to {read.Until.UtcDateTime:yyyy-MM-dd HH:mm} UTC\n");
        if (numbers.Cards == 0)
        {
            return text.Append("no cards").ToString();
        }

        var rescues = numbers.Rescues;
        _ = text.Append(CultureInfo.InvariantCulture, $"Cards: {numbers.Cards}\nFinished: {numbers.Finished}\n")
            .Append(CultureInfo.InvariantCulture, $"Rescued by hand: {rescues.Cards} (run started again {rescues.StartedAgain}, run cancelled {rescues.Cancelled}, moved back {rescues.MovedBack}, hands-off {rescues.HandsOff}, step taken over {rescues.TakenOver})\n")
            .Append(CultureInfo.InvariantCulture, $"Continued by itself: {numbers.ContinuedBySindri?.ToString(CultureInfo.InvariantCulture) ?? "not measured"}\n")
            .Append(CultureInfo.InvariantCulture, $"Waits for a person: {Wait(numbers.WaitForPerson)}\nWaits for a launch slot: {Wait(numbers.WaitForMachine)}\n")
            .Append(CultureInfo.InvariantCulture, $"Steps run again: {numbers.Repeats.Runs} (after a restart, counted apart: {numbers.Repeats.AfterRestart})\n")
            .Append("Not measured: commits by hand, waits for views");
        Names(text, numbers);
        return text.ToString();
    }

    private static void Names(StringBuilder text, BoardNumbers numbers)
    {
        if (numbers.Rescues.Named.Count > 0)
        {
            _ = text.Append("\nRescued cards:");
            foreach (var card in numbers.Rescues.Named)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"\n  {card.Title}: {string.Join(", ", card.Reasons)}");
            }
        }

        if (numbers.Repeats.Named.Count > 0)
        {
            _ = text.Append("\nRepeated steps:");
            foreach (var step in numbers.Repeats.Named)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"\n  {step.Workflow} {step.Step}: {step.Times}");
            }
        }
    }

    private static string Wait(BoardWait wait) =>
        wait.Count == 0 ? "none" : string.Create(CultureInfo.InvariantCulture, $"{wait.Count}, median {Span(wait.MedianSeconds)}, longest {Span(wait.LongestSeconds)}");

    private static string Span(long? seconds)
    {
        var span = TimeSpan.FromSeconds(seconds ?? 0);
        return span.TotalHours >= 1 ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}h {span.Minutes}m")
            : span.TotalMinutes >= 1 ? string.Create(CultureInfo.InvariantCulture, $"{span.Minutes}m {span.Seconds}s")
            : string.Create(CultureInfo.InvariantCulture, $"{span.Seconds}s");
    }

    internal sealed record Parsed(string Board, string Since, bool Public, bool Json, bool NoStart, bool? Fence);
}
