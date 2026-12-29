using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The rows one frame of a pane stream shows (<see cref="TmuxTerminalPaneSource"/>, continued).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
        private const int Reads = 3;   // a pane that prints without a pause still gets its frame

        /// <summary>
        /// The rows this capture shows, with its offset, history size and facts, or null when tmux refused it. tmux counts scrolled rows from the live screen, so
        /// rows printed since <paramref name="facts"/> would move the view: a scrolled capture reads the facts again in the same tmux command, and is repeated with
        /// them when they changed (#7141). With a full history it also captures the rows above the view and holds the view on the last capture's rows by
        /// content (issue 3829): no match keeps the offset and sends what is there.
        /// </summary>
        private async ValueTask<(PaneFacts Facts, List<string> Rows, int Back, int Hist)?> Capture(PaneFacts facts, CancellationToken cancellationToken)
        {
            for (var read = 1; ; read++)
            {
                var (back, hist, extra) = View(facts);
                var captured = back == 0
                    ? await LiveRows(facts, cancellationToken).ConfigureAwait(false)
                    : await ScrolledRows(facts, back, extra, cancellationToken).ConfigureAwait(false);
                if (captured is not var (now, output))
                {
                    return null;
                }

                if (read < Reads && now.Moved(facts))
                {
                    facts = now;
                    continue;
                }

                var all = Rows(output, facts.Height + extra);
                var shift = extra > 0 && _seen is { } seen && seen.Count == facts.Height ? ScrollbackShift.Find(seen, all, extra) ?? 0 : 0;
                var rows = all.GetRange(extra - shift, all.Count - extra);
                _seen = rows;
                return (facts, rows, Hold(back, shift), hist);
            }
        }

        private async ValueTask<(PaneFacts Now, string Output)?> LiveRows(PaneFacts facts, CancellationToken cancellationToken)
        {
            var run = await Call(["capture-pane", "-e", "-p", "-t", target.Pane], stdin: null, cancellationToken).ConfigureAwait(false);
            return run.ExitCode == 0 ? (facts, run.Output) : null;
        }

        private async ValueTask<(PaneFacts Now, string Output)?> ScrolledRows(PaneFacts facts, int back, int extra, CancellationToken cancellationToken)
        {
            string[] capture =
            [
                "capture-pane", "-e", "-p", "-t", target.Pane,
                "-S", (-(back + extra)).ToString(CultureInfo.InvariantCulture),
                "-E", (facts.Height - 1 - back).ToString(CultureInfo.InvariantCulture),
            ];
            var run = await Together([_factsCall, capture], cancellationToken).ConfigureAwait(false);
            var parts = run.Output.Split('\n', 2);
            return run.ExitCode == 0 && Read(parts[0]) is { } now ? (now, parts.Length > 1 ? parts[1] : string.Empty) : null;   // blank rows alone are trimmed away
        }
    }
}
