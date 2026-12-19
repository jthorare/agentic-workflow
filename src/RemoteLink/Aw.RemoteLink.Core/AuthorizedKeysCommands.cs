using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// The commands that edit 'authorized_keys' on the computer. Design choice: shell scripts on the computer, not "read the file, edit in C#, write it back".
/// The read-modify-write has a window in which another writer's line is lost. Add checks that the key is not there, adds a newline first when the file
/// does not end in one, then appends one line with '&gt;&gt;' (a single small write); it never downloads, edits and writes the file back.
/// Remove is the only rewrite (see <see cref="RemoveScript"/>). The one value that goes in is validated first
/// (<see cref="KeyLineParts"/>: letters, digits and '@._-+/=:' only) and wrapped in single quotes that nothing inside can end; a value that fails is
/// refused, never quoted harder.
/// </summary>
public static class AuthorizedKeysCommands
{
    // Both scripts run in the person's login shell (zsh on a Mac), so a variable before '[' is written '${m}': zsh reads '$m[' as a subscript. 'LC_ALL=C' and
    // 'grep -a' because GNU grep calls a file with one odd byte in a comment binary, leaves out lines and still exits 0.

    /// <summary>The script that adds the line in '$l': creates '~/.ssh' (0700) and the file (0600) when missing, adds a newline when the last line has none, appends once. A file it can't read gets nothing.</summary>
    internal const string InstallScript = """LC_ALL=C; export LC_ALL; b="${l#* }"; b="${b%% *}"; umask 077; d="$HOME/.ssh"; f="$d/authorized_keys"; [ -d "$d" ] || mkdir -m 700 "$d" || exit 1; [ -e "$f" ] || : > "$f" || exit 1; [ -r "$f" ] || { echo "can't read $f" >&2; exit 1; }; if grep -av "^[[:space:]]*#" "$f" | grep -aqF -- "$b"; then echo present; exit 0; fi; if [ -s "$f" ] && [ -n "$(tail -c 1 "$f")" ]; then printf '\n' >> "$f" || exit 1; fi; printf '%s\n' "$l" >> "$f" || exit 1; echo added""";

    /// <summary>
    /// The script that removes every line ending in ' sindri-phone:$m', all copies in one go, because two adds that overlap can both write the line. Comment lines
    /// stay. It is the only rewrite. It resolves a symlinked file first ('readlink -f' where there is one, a POSIX loop otherwise), writes the kept lines to a temp
    /// file beside the real target, gives it the target's mode and owner, then renames it over the target with 'mv'. A symlink stays a symlink, and a cut
    /// connection leaves the old file or the new one, never a short one. It says 'none' or 'removed' only after a read that worked and found no such line.
    /// A line that another program adds between the read and the rename is lost, as with any editor that saves the file.
    /// </summary>
    internal const string RemoveScript = """LC_ALL=C; export LC_ALL; f="$HOME/.ssh/authorized_keys"; [ -e "$f" ] || { echo none; exit 0; }; r="$(readlink -f "$f" 2>/dev/null)"; if [ -z "$r" ]; then r="$f"; while [ -L "$r" ]; do x="$(readlink "$r")"; case "$x" in /*) r="$x";; *) r="$(dirname "$r")/$x";; esac; done; fi; [ -f "$r" ] || { echo none; exit 0; }; p="^[[:space:]]*[^#[:space:]].* sindri-phone:${m}[[:space:]]*\$"; n="$(grep -acE "$p" "$r")"; [ $? -le 1 ] && [ -n "$n" ] || { echo "can't read $r" >&2; exit 1; }; if [ "$n" = 0 ]; then echo none; exit 0; fi; t="$(mktemp "$r.sindri-phone.XXXXXX")" || exit 1; trap 'rm -f "$t"' EXIT; grep -avE "$p" "$r" > "$t"; [ $? -le 1 ] || exit 1; chmod "$(stat -c %a "$r" 2>/dev/null || stat -f %Lp "$r")" "$t" 2>/dev/null; chown "$(stat -c %u:%g "$r" 2>/dev/null || stat -f %u:%g "$r")" "$t" 2>/dev/null; mv -f "$t" "$r" || exit 1; n="$(grep -acE "$p" "$r")"; [ "$n" = 0 ] || { echo "the line is still in $r" >&2; exit 1; }; echo removed""";

    private const string InstallHead = "l='";
    private const string RemoveHead = "m='";
    private const string Join = "'; ";

    /// <summary>Builds the command that adds one line.</summary>
    /// <param name="keyLine">The line the phone writes (<see cref="AuthorizedKeyLine.Render"/>).</param>
    /// <returns>The command, or the refusal when the line fails validation.</returns>
    public static Result<string> Install(string keyLine) =>
        KeyLineParts.ReadStrict(keyLine).IsError
            ? RemoteLinkErrors.KeyLineInvalid.With("the key line is not one the phone writes into authorized_keys")
            : InstallHead + keyLine + Join + InstallScript;

    /// <summary>Builds the command that removes the phone's line or lines.</summary>
    /// <param name="marker">The marker of this phone and computer pairing.</param>
    /// <returns>The command, or the refusal when the marker fails validation.</returns>
    public static Result<string> Remove(string marker) =>
        KeyLineParts.IsMarker(marker)
            ? RemoveHead + marker + Join + RemoveScript
            : RemoteLinkErrors.KeyLineInvalid.With("the marker is 1 to 64 letters, digits or hyphens");

    /// <summary>Tells whether an install command succeeded, either by adding the line or because the key was there already.</summary>
    /// <param name="run">What the command did.</param>
    /// <returns>True when it exited 0 and said 'added' or 'present'.</returns>
    public static bool Installed(SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.ExitCode == 0 && (run.Stdout.Contains("added", StringComparison.Ordinal) || run.Stdout.Contains("present", StringComparison.Ordinal));
    }

    /// <summary>Tells whether a remove command succeeded, with or without a line to remove.</summary>
    /// <param name="run">What the command did.</param>
    /// <returns>True when it exited 0 and said 'removed' or 'none'.</returns>
    public static bool Removed(SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.ExitCode == 0 && (run.Stdout.Contains("removed", StringComparison.Ordinal) || run.Stdout.Contains("none", StringComparison.Ordinal));
    }

    /// <summary>Reads the key line back out of an install command this class built.</summary>
    /// <param name="command">A command.</param>
    /// <returns>The key line, or null when the command is not an install command.</returns>
    internal static string? ReadInstall(string command) => Between(command, InstallHead, Join + InstallScript);

    /// <summary>Reads the marker back out of a remove command this class built.</summary>
    /// <param name="command">A command.</param>
    /// <returns>The marker, or null when the command is not a remove command.</returns>
    internal static string? ReadRemove(string command) => Between(command, RemoveHead, Join + RemoveScript);

    private static string? Between(string command, string head, string tail) =>
        command.StartsWith(head, StringComparison.Ordinal) && command.EndsWith(tail, StringComparison.Ordinal) && command.Length > head.Length + tail.Length
            ? command[head.Length..^tail.Length]
            : null;
}
