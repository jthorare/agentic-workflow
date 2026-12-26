using System.Text.RegularExpressions;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary><see cref="IAgentScreen"/> over one frame of the session's terminal. A screen that can't be read counts as a question.</summary>
internal sealed partial class AgentScreen(ITerminalPaneSource panes, TimeProvider time) : IAgentScreen
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(3);

    public async ValueTask<bool> TakesText(SessionRef session, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(_wait, time);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            var opened = await panes.Open(session, size: null, both.Token).ConfigureAwait(false);
            if (opened.IsError)
            {
                return false;
            }

            await using (opened.Value.ConfigureAwait(false))
            {
                await foreach (var frame in opened.Value.Frames(both.Token).ConfigureAwait(false))
                {
                    return !frame.Dead && Takes(frame.Rows);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        return false;
    }

    /// <summary>Whether these rows show an input box and no question.</summary>
    /// <param name="rows">The screen's rows, with or without their colours.</param>
    /// <returns>True when a path may be pasted.</returns>
    internal static bool Takes(IEnumerable<string> rows)
    {
        var screen = string.Join('\n', rows.Select(static r => Escape.Replace(r, string.Empty)));
        return AgentInputBox.Holds(screen, "x") is not null && !AgentInputBox.AsksToPick(screen);
    }

    [GeneratedRegex("\u001b\\[[0-9;:?]*[ -/]*[@-~]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Escape { get; }
}
