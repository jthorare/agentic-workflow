using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The rows one frame of a pane stream shows (<see cref="TmuxTerminalPaneSource"/>, continued).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
        private const int Reads = 3;   // a pane that outruns the spare rows still gets its frame
        private const int MostSpare = 2000;

        /// <summary>
        /// The rows this capture shows, with its offset, history size and facts, or null when tmux refused it. tmux counts scrolled rows from the live screen, so
        /// rows printed since <paramref name="facts"/> would move the view: a scrolled capture reads the facts again in the same tmux command, and the view is cut
        /// out of its rows by those facts (#7141). When the view is not in them, the next read takes spare rows above it, more than were just printed.
        /// With a full history it also captures the rows above the view and holds the view on the last capture's rows by content (issue 3829): no match keeps
        /// the offset and sends what is there.
        /// </summary>
        private async ValueTask<(PaneFacts Facts, List<string> Rows, int Back, int Hist)?> Capture(PaneFacts facts, CancellationToken cancellationToken)
        {
            var spare = 0;
            for (var read = 1; ; read++)
            {
                var view = View(facts);
                if (view.Back == 0)
                {
                    return await LiveRows(facts, view.Hist, cancellationToken).ConfigureAwait(false);
                }

                var above = view.Back + view.Extra + spare;   // may pass the oldest row: the rows printed meanwhile make room above a view at the top
                if (await ScrolledRows(facts, view.Back, above, cancellationToken).ConfigureAwait(false) is not var (now, all))
                {
                    return null;
                }

                var sameHeight = now.Height == facts.Height;
                if (now.Moved(facts))
                {
                    spare = Math.Clamp(4 * Math.Abs(now.Hist - facts.Hist), facts.Height, MostSpare);
                    facts = now;
                    view = View(now);
                }

                var start = Math.Min(above, now.Hist) - view.Back - view.Extra;   // tmux starts at the oldest row when fewer are left
                var found = sameHeight && start >= 0 && start + view.Extra + facts.Height <= all.Count;
                if (found || read == Reads)
                {
                    return Shown(facts, view, found ? all.GetRange(start, view.Extra + facts.Height) : null, all);
                }
            }
        }

        /// <summary>The frame's rows: the view inside <paramref name="cut"/> (its extra rows first), or the oldest rows captured when the view was not among them.</summary>
        private (PaneFacts Facts, List<string> Rows, int Back, int Hist) Shown(PaneFacts facts, (int Back, int Hist, int Extra) view, List<string>? cut, List<string> all)
        {
            if (cut is null)
            {
                _seen = Fit(all, facts.Height);
                return (facts, _seen, Hold(view.Back, 0), view.Hist);
            }

            var shift = view.Extra > 0 && _seen is { } seen && seen.Count == facts.Height ? ScrollbackShift.Find(seen, cut, view.Extra) ?? 0 : 0;
            _seen = cut.GetRange(view.Extra - shift, facts.Height);
            return (facts, _seen, Hold(view.Back, shift), view.Hist);
        }

        private async ValueTask<(PaneFacts Facts, List<string> Rows, int Back, int Hist)?> LiveRows(PaneFacts facts, int hist, CancellationToken cancellationToken)
        {
            var run = await Call(["capture-pane", "-e", "-p", "-t", target.Pane], stdin: null, cancellationToken).ConfigureAwait(false);
            if (run.ExitCode != 0)
            {
                return null;
            }

            _seen = Rows(run.Output, facts.Height);
            return (facts, _seen, Hold(0, 0), hist);
        }

        /// <summary>The rows from <paramref name="above"/> rows over the live screen's top to the last row of a view at <paramref name="back"/>, and the facts they were read with.</summary>
        private async ValueTask<(PaneFacts Now, List<string> Rows)?> ScrolledRows(PaneFacts facts, int back, int above, CancellationToken cancellationToken)
        {
            string[] capture =
            [
                "capture-pane", "-e", "-p", "-t", target.Pane,
                "-S", (-above).ToString(CultureInfo.InvariantCulture),
                "-E", (facts.Height - 1 - back).ToString(CultureInfo.InvariantCulture),
            ];
            var run = await Together([_factsCall, capture], cancellationToken).ConfigureAwait(false);
            var parts = run.Output.Split('\n', 2);
            if (run.ExitCode != 0 || Read(parts[0]) is not { } now)
            {
                return null;
            }

            var rows = Math.Max(1, Math.Min(above, now.Hist) - back + facts.Height);   // fewer than the height when the history shrank below the view
            return (now, Rows(parts.Length > 1 ? parts[1] : string.Empty, rows));   // blank rows alone are trimmed away
        }

        private static List<string> Fit(List<string> rows, int height) =>
            [.. rows.Take(height), .. Enumerable.Repeat(string.Empty, Math.Max(0, height - rows.Count))];
    }
}
