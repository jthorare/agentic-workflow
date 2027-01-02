using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri board outcomes': what every card of a board proved, the finished ones included. Exit 0 when every card is proven, 1 when one is not, 2 on an error.</summary>
/// <param name="client">The control plane.</param>
/// <param name="output">Where the answer goes.</param>
/// <param name="ensureRunning">Starts the control plane unless '--no-start' is set.</param>
/// <param name="stdoutIsTerminal">Whether a person reads the answer; a pipe gets fenced text.</param>
internal sealed class BoardOutcomesVerb(
    ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning,
    Func<bool>? stdoutIsTerminal)
{
    internal const string Usage = "board outcomes <board> [--json] [--fence | --no-fence] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (BoardCardArgs.Parse(args) is not { Words.Count: 1 } parsed || !Shaped(parsed))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = "/sindri/boards/" + Uri.EscapeDataString(parsed.Words[0]) + "/outcomes" + (Fenced(parsed) ? "?fence=1" : string.Empty);
        var answer = await client.GetView<GetBoardOutcomesResponse>(route, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var read = answer.Value.Value;
        var code = read.ProvenCount + read.ExemptCount == read.Outcomes.Count ? 0 : 1;
        return parsed.Has("--json")
            ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false)
            : await output.Text(Text(read), code).ConfigureAwait(false);
    }

    private static bool Shaped(BoardCardArgs parsed) =>
        parsed.Only("--json", "--fence", "--no-fence", "--no-start") && !(parsed.Has("--fence") && parsed.Has("--no-fence"));

    private bool Fenced(BoardCardArgs parsed) =>
        parsed.Has("--fence") || (!parsed.Has("--no-fence") && !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected));

    private static string Text(GetBoardOutcomesResponse read)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture,
            $"Proven {read.ProvenCount}, unproven {read.UnprovenCount}, stale {read.StaleCount}, waiting for your look {read.SubjectivePendingCount}, "
                + $"exempt {read.ExemptCount}\n");
        foreach (var line in read.Outcomes)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {Word(line.Status)}  {line.Card.Value}  {line.CardTitle}");
            if (line.Outcome is { } outcome)
            {
                _ = text.Append("  ").Append(CardProofVerbs.Line(outcome));
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    private static string Word(BoardProofStatus status) => status switch
    {
        BoardProofStatus.Proven => "proven",
        BoardProofStatus.Stale => "stale",
        BoardProofStatus.Exempt => "exempt",
        BoardProofStatus.SubjectivePending => "look",
        BoardProofStatus.Unproven or _ => "unproven",
    };
}
