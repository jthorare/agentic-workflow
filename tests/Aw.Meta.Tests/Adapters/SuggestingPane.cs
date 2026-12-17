using Aw.Meta.Core.Commands;
using Aw.Meta.Infrastructure.Processes;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Adapters;

/// <summary>
/// The real tmux adapter over a scripted tmux whose pane t1-api runs a Claude at its prompt. Whenever its input box is empty, Claude draws a
/// suggested prompt in it: dim with -e (less its first letter under a drawn cursor), and as plain text without -e, as tmux does (#5440).
/// </summary>
internal sealed class SuggestingPane
{
    internal const string Session = "t1-api";
    internal const string Suggestion = "run the tests now";

    private const string Esc = "\u001b";
    private const string Rule = "────────────────────";

    internal SuggestingPane(MetaWorld world, string draft = "")
    {
        Box = draft;
        var runner = new InMemoryCommandRunner()
            .When("display-message", static r => Ok(r.Argv[^1] switch { "#{pane_pid}" => "4242\n", "#{pane_width}" => "160\n", _ => "claude\n" }))
            .When("list-clients")
            .When("capture-pane", r => Ok(Screen(r.Argv.Contains("-e", StringComparer.Ordinal))))
            .When("send-keys", Keys);
        Pane = new TmuxLanePane(runner, "tmux-never-started", "t1", world.Config, world.Delay);
    }

    internal TmuxLanePane Pane { get; }

    /// <summary>What is typed in the box; each line is a row.</summary>
    internal string Box { get; private set; }

    /// <summary>Whether the box ignores Ctrl+U and Backspace.</summary>
    internal bool IgnoreClear { get; init; }

    /// <summary>Whether Claude draws the cursor itself: the suggestion's first letter is in reverse video then, and not dim.</summary>
    internal bool DrawnCursor { get; init; }

    internal int Enters { get; private set; }

    private static CommandResult Ok(string stdout) => new(0, stdout, string.Empty, TimedOut: false);

    private string Screen(bool styled)
    {
        var text = Box.Length > 0 ? Box.Replace("\n", "\n  ", StringComparison.Ordinal)
            : !styled ? Suggestion
            : DrawnCursor ? $"{Esc}[7m{Suggestion[0]}{Esc}[0;2m{Suggestion[1..]}{Esc}[0m"
            : $"{Esc}[2m{Suggestion}{Esc}[0m";
        return $"⏺ Done.\n{Rule}\n❯\u00a0{text}\n{Rule}\n";
    }

    private CommandResult Keys(CommandRequest request)
    {
        var key = request.Argv[^1];
        if (string.Equals(request.Argv[^2], "-l", StringComparison.Ordinal))
        {
            Box += key;
        }
        else if (string.Equals(key, "Enter", StringComparison.Ordinal))
        {
            Enters++;
        }
        else if (!IgnoreClear)
        {
            // Ctrl+U clears back to the start of the row, Backspace takes one character: the row's break when the row is empty.
            Box = string.Equals(key, "C-u", StringComparison.Ordinal) ? Box[..(Box.LastIndexOf('\n') + 1)] : Box[..Math.Max(0, Box.Length - 1)];
        }

        return Ok(string.Empty);
    }
}
