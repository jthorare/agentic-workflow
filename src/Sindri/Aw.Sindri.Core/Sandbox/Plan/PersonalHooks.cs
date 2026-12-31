using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// A person's own hooks in a sandboxed session (#6182): the ones <see cref="HookInventory"/> doesn't list. None is removed, because one may be a guard.
/// A hook that is one plain command gets a presence check in the session's copy, so a program the sandbox lacks no longer errors on every tool call,
/// and the launch names that program once (<see cref="Notes"/>).
/// </summary>
public static partial class PersonalHooks
{
    private const string Prefix = "command -v ";
    private const string Middle = " >/dev/null 2>&1 || exit 0; ";

    // An entry with one of these says how it runs or what a failure means: with 'args' no shell reads the command, and a check would turn a block into a pass.
    private static readonly string[] _runSettings = ["args", "onFailure", "shell"];

    // The shell has these itself (sh and bash), so no file says whether they run.
    private static readonly string[] _builtins =
    [
        ".", ":", "[", "alias", "bg", "break", "builtin", "caller", "cd", "chdir", "command", "compgen", "complete", "compopt", "continue", "declare",
        "dirs", "disown", "echo", "enable", "eval", "exec", "exit", "export", "false", "fc", "fg", "getopts", "hash", "help", "history", "jobs",
        "kill", "let", "local", "logout", "mapfile", "popd", "printf", "pushd", "pwd", "read", "readarray", "readonly", "return", "set", "shift",
        "shopt", "source", "suspend", "test", "times", "trap", "true", "type", "typeset", "ulimit", "umask", "unalias", "unset", "wait",
    ];

    /// <summary>
    /// The command with its presence check, or the command itself: only one plain command (words, no quotes, variables, pipes or separators) is changed.
    /// A program that is there runs as before, with its own exit code. An entry with 'args', 'onFailure' or 'shell' stays as written. 'WorktreeCreate' is left alone: there an exit 0 without a path is a failure too.
    /// </summary>
    /// <param name="command">The command text of one settings hook entry.</param>
    /// <param name="eventName">The hook event the entry is registered for.</param>
    /// <returns>The command the session's copy holds.</returns>
    public static string Guard(string command, string eventName)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(eventName);
        if (NativeProgram(command) is { } binary)
        {
            // A missing guard must block the tool. The dispatcher is on the read-only C# stamp mount.
            return $"[ -x {binary} ] || {{ echo 'aw-hook is missing from the sandbox mount' >&2; exit 2; }}; "
                + command.Replace(" --provider ", $" --sandbox --exclude {HookInventory.NativeExclusions} --provider ", StringComparison.Ordinal);
        }

        if (string.Equals(eventName, "WorktreeCreate", StringComparison.Ordinal) || !PlainCommand.IsMatch(command))
        {
            return command;
        }

        var space = command.IndexOf(' ', StringComparison.Ordinal);
        var program = space < 0 ? command : command[..space];
        return _builtins.Contains(program, StringComparer.Ordinal) || HookInventory.Scripts.Any(s => DroppedHooks.Names(command, s.Name))
            ? command
            : Prefix + program + Middle + command;
    }

    private static string? NativeProgram(string command)
    {
        if (!command.Contains(" --provider ", StringComparison.Ordinal) || command.Contains(" --sandbox ", StringComparison.Ordinal))
        {
            return null;
        }

        var match = Dispatcher.Match(command);
        return match.Success ? match.Value : null;
    }

    // setup uses jq @sh for absolute paths. The template uses a double-quoted HOME path.
    [GeneratedRegex("""\A(?:'/(?:[^'\r\n]|'\\'')*/aw-hook'|"\$HOME/[A-Za-z0-9_./ -]+/aw-hook"|(?:/[A-Za-z0-9_./-]+/)?aw-hook)(?= )""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Dispatcher { get; }

    /// <summary>One line for each program that a checked hook needs and the session can't run. The line holds the program's name, never the command.</summary>
    /// <param name="settingsJson">The session's copy of the hook file.</param>
    /// <param name="mounts">The plan's mount stack.</param>
    /// <param name="searchPath">The session's PATH.</param>
    /// <param name="home">The session's HOME, for a leading '~/'.</param>
    /// <param name="executable">The real path of an executable file on the host, or null when there is none.</param>
    /// <returns>The notes; empty when every program is there or the text is not JSON.</returns>
    public static IReadOnlyList<string> Notes(string settingsJson, IReadOnlyList<PlanMount> mounts, string searchPath, string home, Func<string, string?> executable)
    {
        ArgumentNullException.ThrowIfNull(searchPath);
        ArgumentNullException.ThrowIfNull(executable);
        var directories = searchPath.Split(':', StringSplitOptions.RemoveEmptyEntries);
        bool Runs(string program)
        {
            var candidates = program.StartsWith("~/", StringComparison.Ordinal) ? [home + program[1..]]
                : program.Contains('/', StringComparison.Ordinal) ? [program]
                : directories.Select(d => d + "/" + program);
            return candidates.Any(c => !PlanArgvPaths.Hidden(mounts, c) && executable(c) is { } real && !PlanArgvPaths.Hidden(mounts, real));
        }

        return [.. CheckedPrograms(settingsJson).Where(p => !Runs(p))
            .Select(p => p[(p.LastIndexOf('/') + 1)..])
            .Distinct(StringComparer.Ordinal)
            .Select(static name => $"a personal hook can't run in this session: '{name}' is not there (the hook does nothing)")];
    }

    // The programs named by the presence checks in the hook entries of a filtered copy: one word each, so no command line gets into a note.
    private static List<string> CheckedPrograms(string settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        try
        {
            using var document = JsonDocument.Parse(settingsJson, DroppedHooks.Lenient);
            return [.. Property(document.RootElement, "hooks") is { ValueKind: JsonValueKind.Object } events
                ? events.EnumerateObject().SelectMany(static e => Items(e.Value)).SelectMany(static group => Items(Property(group, "hooks"))).Select(Checked).OfType<string>()
                : []];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static JsonElement? Property(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var found) ? found : null;

    private static JsonElement.ArrayEnumerator Items(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : default;

    // The program of one entry's presence check, or null when the entry has none.
    private static string? Checked(JsonElement entry)
    {
        if (Property(entry, "command") is not { ValueKind: JsonValueKind.String } command || command.GetString() is not { } text || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var end = text.IndexOf(Middle, StringComparison.Ordinal);
        return end > Prefix.Length && text[Prefix.Length..end] is var program && !program.Contains(' ', StringComparison.Ordinal) ? program : null;
    }

    /// <summary>Guards every personal command under the 'hooks' object; true when one changed.</summary>
    internal static bool GuardAll(JsonObject events)
    {
        var changed = false;
        foreach (var (eventName, value) in events)
        {
            foreach (var group in value as JsonArray ?? [])
            {
                changed |= GuardGroup((group as JsonObject)?["hooks"] as JsonArray, eventName);
            }
        }

        return changed;
    }

    private static bool GuardGroup(JsonArray? entries, string eventName)
    {
        var changed = false;
        foreach (var hook in (entries ?? []).OfType<JsonObject>())
        {
            if (!_runSettings.Any(hook.ContainsKey) && hook["command"] is JsonValue node && node.TryGetValue<string>(out var command)
                && Guard(command, eventName) is var guarded && !string.Equals(guarded, command, StringComparison.Ordinal))
            {
                hook["command"] = guarded;
                changed = true;
            }
        }

        return changed;
    }

    // The first word has no '=', so a variable in front is not plain.
    [GeneratedRegex(@"\A[A-Za-z0-9_./~-]+( +[A-Za-z0-9_./=:@,+-]+)*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainCommand { get; }
}
