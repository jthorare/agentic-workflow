namespace Aw.Meta.Core.Commands;

/// <summary>
/// The request and the check for a command whose output is parsed: a cut answer must never pass for a whole one. The runner keeps the last characters of each
/// stream and does not say when it dropped the start: a stream that fills the tail is the only sign, and such a result is refused.
/// </summary>
public static class WholeOutput
{
    /// <summary>The most characters kept of each output stream: 16 Mi, some forty times the longest answer seen (`gh pr list` with comments, 353277 characters, issue 5233).</summary>
    public const int CharacterCap = 16 * 1024 * 1024;

    /// <summary>A request that keeps up to <see cref="CharacterCap"/> characters of each stream. Check its result with <see cref="IsCut"/> before reading it.</summary>
    /// <param name="argv">The program and its arguments.</param>
    /// <param name="timeout">How long it may run before it is killed.</param>
    /// <returns>The request.</returns>
    public static CommandRequest Request(IReadOnlyList<string> argv, TimeSpan timeout) => new(argv, timeout) { TailCharacters = CharacterCap };

    /// <summary>Whether a stream of the result of a <see cref="Request"/> reached the cap, so its start may be missing.</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the output must not be read.</returns>
    public static bool IsCut(CommandResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Stdout.Length >= CharacterCap || result.Stderr.Length >= CharacterCap;
    }
}
