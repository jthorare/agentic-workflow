using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A made-up tmux whose pane shows Claude Code's prompt with vim keys: a frame, the mark, and "-- INSERT --" or "-- VISUAL --" under it. Normal mode draws nothing, as in Claude Code 2.1.358.
/// In normal mode only the letter i does something, in visual mode only Escape.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
internal sealed class FakeClaudePrompt : IDisposable
{
    private readonly PrivateTmux _tmux = new();

    /// <param name="mode">insert, normal, visual, plain (no vim keys) or stuck (no key does anything).</param>
    /// <param name="box">What a person left in the box.</param>
    /// <param name="hidden">Whether a setting hides the mode's name.</param>
    /// <param name="suggestion">The prompt Claude suggests in an empty box, in dim text.</param>
    internal FakeClaudePrompt(string mode, string box = "", bool hidden = false, string suggestion = "")
    {
        File.WriteAllText(At("mode"), mode);
        File.WriteAllText(At("box"), box);
        File.WriteAllText(At("suggestion"), suggestion);
        File.WriteAllText(At("sent"), string.Empty);
        File.WriteAllText(At("keys"), string.Empty);
        var script = At("fake-tmux");
        _ = ExecutableScript.Write(script, $"cd '{_tmux.Scratch}'\nhidden={(hidden ? "1" : "0")}\n" + Script);
        Host = new TmuxSessionHost(new TmuxHostOptions(script, "never-a-server"));
    }

    internal TmuxSessionHost Host { get; }

    internal string Box => File.ReadAllText(At("box"));

    internal string Mode => File.ReadAllText(At("mode"));

    /// <summary>What Enter submitted.</summary>
    internal string Sent => File.ReadAllText(At("sent"));

    /// <summary>Each key or text that was sent to the pane.</summary>
    internal string[] Keys => File.ReadAllLines(At("keys"));

    public void Dispose() => _tmux.Dispose();

    private string At(string name) => Path.Combine(_tmux.Scratch, name);

#pragma warning disable MA0136 // why: a shell script, and no test of it runs on Windows, where a checkout could change its line ends
    private const string Script = """
        for last; do :; done
        mode=$(cat mode); box=$(cat box)
        rule='────────────────────'
        case " $* " in
          *" display-message "*) echo '0 0';;
          *" capture-pane "*)
            case " $* " in *" -e "*) dim='\033[2m'; color='\033[38;5;2m'; plain='\033[0m';; *) dim=''; color=''; plain='';; esac
            [ -n "$box" ] || box="$dim$(cat suggestion)$plain"
            printf "Done.\n$color%s$plain\n❯ %b\n%s\n" "$rule" "$box" "$rule"
            case "$hidden$mode" in 0insert) echo '  -- INSERT -- auto mode on';; 0visual) echo '  -- VISUAL -- auto mode on';; *) echo '  auto mode on';; esac;;
          *" send-keys "*)
            printf '%s\n' "$last" >> keys
            case "$mode:$last" in
              stuck:*) ;;
              visual:Escape) printf normal > mode;;
              visual:*) ;;
              normal:i) printf insert > mode;;
              normal:*) ;;
              *:Enter) printf '%s\n' "$box" >> sent; : > box;;
              *:BSpace) printf '%s' "${box%?}" > box;;
              *) printf '%s%s' "$box" "$last" > box;;
            esac;;
        esac

        """;
#pragma warning restore MA0136
}
