using System.Globalization;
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
    /// <param name="next">The whole screen from the first typed text on; empty: the prompt stays.</param>
    /// <param name="late">How many reads after the first key still show the empty box, and no mode.</param>
    /// <param name="unread">How many reads after the first key fail.</param>
    /// <param name="name">The session's name in the rule above the box. Every launch of Sindri has one.</param>
    internal FakeClaudePrompt(
        string mode, string box = "", bool hidden = false, string suggestion = "", string next = "", int late = 0, int unread = 0,
        string name = "snd-LCH-ffa2edfaad4f370390219938d961eb06")
    {
        File.WriteAllText(At("next"), next);
        File.WriteAllText(At("unread"), unread.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(At("late"), late.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(At("mode"), mode);
        File.WriteAllText(At("box"), box);
        File.WriteAllText(At("suggestion"), suggestion);
        File.WriteAllText(At("sent"), string.Empty);
        File.WriteAllText(At("keys"), string.Empty);
        var script = At("fake-tmux");
        _ = ExecutableScript.Write(script, $"cd '{_tmux.Scratch}'\nhidden={(hidden ? "1" : "0")}\nname='{name}'\n" + Script);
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
            unread=$(cat unread); [ -s keys ] && [ "$unread" -gt 0 ] && { echo $((unread - 1)) > unread; exit 1; }
            [ -s next ] && [ -s keys ] && { cat next; exit 0; }
            late=$(cat late); [ -s keys ] && [ "$late" -gt 0 ] && { echo $((late - 1)) > late; box=''; mode=plain; }
            case " $* " in *" -e "*) dim='\033[2m'; color='\033[38;5;2m'; plain='\033[0m';; *) dim=''; color=''; plain='';; esac
            [ -n "$box" ] || box="$dim$(cat suggestion)$plain"
            mark='❯'; case "$box" in '!'*) mark='!'; box=${box#!};; esac
            top=$rule; [ -z "$name" ] || top="$rule $name ─"
            # a box that is too small for its text shows the end only, without the mark
            [ "${#box}" -le 400 ] || { box=$(printf '%s' "$box" | tail -c 200); mark=' '; top="─── ↑ 2 more $top"; }
            printf "Done.\n$color%s$plain\n$mark %b\n%s\n" "$top" "$box" "$rule"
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
