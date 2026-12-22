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
    internal const string InstallScript = """LC_ALL=C; export LC_ALL; b="${l#* }"; b="${b%% *}"; umask 077; d="$HOME/.ssh"; f="$d/authorized_keys"; [ -d "$d" ] || mkdir -m 700 "$d" || exit 1; [ -e "$f" ] || [ ! -L "$f" ] || { echo "$f points to a file that isn't there" >&2; exit 1; }; [ -e "$f" ] || : > "$f" || exit 1; [ -f "$f" ] && [ -r "$f" ] || { echo "can't read $f" >&2; exit 1; }; if grep -av "^[[:space:]]*#" "$f" | grep -aqF -- "$b"; then echo present; exit 0; fi; if [ -s "$f" ] && [ -n "$(tail -c 1 "$f")" ]; then printf '\n' >> "$f" || exit 1; fi; printf '%s\n' "$l" >> "$f" || exit 1; grep -aqxF -- "$l" "$f" || { echo "the new line isn't in $f" >&2; exit 1; }; echo added""";

    /// <summary>
    /// The script that removes every line ending in the ' sindri-phone:' marker of the line in '$l', all copies in one go, because two adds that overlap can both
    /// write the line. Comment lines stay. It is the only rewrite, and it fails closed: an exit other than 0 says on stderr what is wrong.
    /// 1. 'none' only when the folder can be read and has no such line and no other line with this key. A folder it can't enter or a link to a missing file fails.
    /// 2. It resolves a symlinked file ('readlink -f' where there is one, a POSIX loop otherwise) and writes the kept lines to a temp file beside the real target.
    /// 3. Before the rename, the kept and the removed lines must add up to the old file, in lines and in bytes, and the key must be gone. If not, the old file stays.
    /// 4. It gives the temp file the target's mode and owner and renames it over the target, so a cut connection leaves the old file or the new one, never a short
    ///    one. A symlink stays a symlink. Then it reads the file again and says 'removed' only when the line and the key are gone.
    /// A line that another program adds between the last check and the rename is lost, as with any editor that saves the file. So is an ACL on the file.
    /// </summary>
    internal const string RemoveScript = """LC_ALL=C; export LC_ALL; fail() { echo "$1" >&2; exit 1; }; b="${l#* }"; b="${b%% *}"; m="${l##*:}"; d="$HOME/.ssh"; f="$d/authorized_keys"; p="^[[:space:]]*[^#[:space:]].* sindri-phone:${m}[[:space:]]*\$"; held() { [ "$(grep -av "^[[:space:]]*#" "$1" | grep -acF -- "$b")" != 0 ]; }; [ -d "$HOME" ] && [ -x "$HOME" ] || fail "can't open $HOME"; if [ ! -e "$d" ] && [ ! -L "$d" ]; then echo none; exit 0; fi; [ -d "$d" ] && [ -r "$d" ] && [ -x "$d" ] || fail "can't open $d"; if [ ! -e "$f" ] && [ ! -L "$f" ]; then echo none; exit 0; fi; [ -e "$f" ] || fail "$f points to a file that isn't there"; r="$(readlink -f "$f" 2>/dev/null)"; if [ -z "$r" ]; then r="$f"; while [ -L "$r" ]; do x="$(readlink "$r")"; case "$x" in /*) r="$x";; *) r="$(dirname "$r")/$x";; esac; done; fi; [ -f "$r" ] && [ -r "$r" ] || fail "can't read $r"; n="$(grep -acE "$p" "$r")"; [ $? -le 1 ] && [ -n "$n" ] || fail "can't read $r"; if [ "$n" = 0 ]; then held "$r" && fail "a line in $r that this phone didn't write holds its key"; echo none; exit 0; fi; t="$(mktemp "$r.sindri-phone.XXXXXX")" || exit 1; trap 'rm -f "$t"' EXIT; grep -avE "$p" "$r" > "$t"; [ $? -le 1 ] || exit 1; u=$((1 - $(tail -c 1 "$r" | wc -l))); [ $(($(wc -l < "$r") + u)) -eq $(($(wc -l < "$t") + n)) ] && [ $(($(wc -c < "$r") + u)) -eq $(($(wc -c < "$t") + $(grep -aE "$p" "$r" | wc -c))) ] || fail "the new file isn't the old one without this phone's line, so $r was left as it is"; held "$t" && fail "another line in $r holds this phone's key, so $r was left as it is"; chmod "$(stat -c %a "$r" 2>/dev/null || stat -f %Lp "$r")" "$t" 2>/dev/null; chown "$(stat -c %u:%g "$r" 2>/dev/null || stat -f %u:%g "$r")" "$t" 2>/dev/null; mv -f "$t" "$r" || exit 1; [ "$(grep -acE "$p" "$r")" = 0 ] && ! held "$r" || fail "the line is still in $r"; echo removed""";

    private const string Head = "l='";
    private const string Join = "'; ";

    /// <summary>Builds the command that adds one line.</summary>
    /// <param name="keyLine">The line the phone writes (<see cref="AuthorizedKeyLine.Render"/>).</param>
    /// <returns>The command, or the refusal when the line fails validation.</returns>
    public static Result<string> Install(string keyLine) =>
        KeyLineParts.ReadStrict(keyLine).IsError
            ? RemoteLinkErrors.KeyLineInvalid.With("the key line is not one the phone writes into authorized_keys")
            : Head + keyLine + Join + InstallScript;

    /// <summary>Builds the command that removes the phone's line or lines.</summary>
    /// <param name="keyLine">The line the phone writes (<see cref="AuthorizedKeyLine.Render"/>): its marker finds the lines, and its key must be gone afterwards.</param>
    /// <returns>The command, or the refusal when the line fails validation.</returns>
    public static Result<string> Remove(string keyLine) =>
        KeyLineParts.ReadStrict(keyLine).IsError
            ? RemoteLinkErrors.KeyLineInvalid.With("the key line is not one the phone writes into authorized_keys")
            : Head + keyLine + Join + RemoveScript;

    /// <summary>Tells whether an install command succeeded, either by adding the line or because the key was there already.</summary>
    /// <param name="run">What the command did.</param>
    /// <returns>True when it exited 0 and said 'added' or 'present'.</returns>
    public static bool Installed(SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.ExitCode == 0 && (run.Stdout.Contains("added", StringComparison.Ordinal) || run.Stdout.Contains("present", StringComparison.Ordinal));
    }

    /// <summary>
    /// Tells whether a remove command took the key away. 'none' is not that: the phone signed in with the key to run it, so a file without the key means that the
    /// computer takes it from somewhere else.
    /// </summary>
    /// <param name="run">What the command did.</param>
    /// <returns>True when it exited 0 and said 'removed'.</returns>
    public static bool Removed(SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.ExitCode == 0 && run.Stdout.Contains("removed", StringComparison.Ordinal);
    }

    /// <summary>Reads the key line back out of an install command this class built.</summary>
    /// <param name="command">A command.</param>
    /// <returns>The key line, or null when the command is not an install command.</returns>
    internal static string? ReadInstall(string command) => Between(command, Head, Join + InstallScript);

    /// <summary>Reads the key line back out of a remove command this class built.</summary>
    /// <param name="command">A command.</param>
    /// <returns>The key line, or null when the command is not a remove command.</returns>
    internal static string? ReadRemove(string command) => Between(command, Head, Join + RemoveScript);

    private static string? Between(string command, string head, string tail) =>
        command.StartsWith(head, StringComparison.Ordinal) && command.EndsWith(tail, StringComparison.Ordinal) && command.Length > head.Length + tail.Length
            ? command[head.Length..^tail.Length]
            : null;
}
