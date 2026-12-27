namespace Aw.Sindri.Core.Launch;

/// <summary>Why tmux can't run an agent here, in the words that a failed start, the card, the New agent form and <c lang="text">sindri doctor</c> share.</summary>
/// <param name="What">What is wrong, in whole sentences.</param>
/// <param name="Fix">What to do first, without a full stop; null when trying again is enough.</param>
public sealed record TmuxProblem(string What, string? Fix)
{
    /// <summary>No tmux program was found.</summary>
    public const string NotInstalled = "not-installed";

    /// <summary>tmux is older than Sindri needs.</summary>
    public const string TooOld = "too-old";

    /// <summary>tmux is there but took too long to say its version.</summary>
    public const string NoAnswer = "no-answer";

    /// <summary>tmux is there but ended with an error.</summary>
    public const string Broken = "broken";

    private static readonly string[] _codes = [NotInstalled, TooOld, NoAnswer, Broken];

    /// <summary>The problem and the fix as one text.</summary>
    public string Text => Fix is null ? What : $"{What} {Fix}.";

    /// <summary>The words for what the probe found.</summary>
    /// <param name="code">The probe's word (<see cref="HostFacts.Problem"/>); one that is not known reads as <see cref="Broken"/>.</param>
    /// <param name="mac">True on macOS, where Homebrew installs tmux.</param>
    /// <returns>The problem.</returns>
    public static TmuxProblem Of(string? code, bool mac) => code switch
    {
        NotInstalled => new("tmux is not installed on this computer. Sindri runs its agents in tmux.", "Install it with " + Command(mac, "install")),
        TooOld => new("The tmux on this computer is too old. Sindri runs its agents in tmux and needs version 3.2 or newer.", "Update it with " + Command(mac, "upgrade")),
        NoAnswer => new("tmux is installed, but it did not answer in time.", Fix: null),
        _ => new("tmux is installed, but it does not run. Sindri runs its agents in tmux.", "Install it again with " + Command(mac, "reinstall")),
    };

    /// <summary>The problem a failed launch's message tells of.</summary>
    /// <param name="message">The message, also one that an older Sindri recorded.</param>
    /// <param name="mac">True on macOS.</param>
    /// <returns>The problem, or null when the message tells of something else.</returns>
    public static TmuxProblem? In(string message, bool mac)
    {
        ArgumentNullException.ThrowIfNull(message);
        return _codes.Select(code => Of(code, mac)).FirstOrDefault(p => message.Contains(p.What, StringComparison.Ordinal))
            ?? (Has(message, "tmux is not installed") || Has(message, "tmux not-installed") ? Of(NotInstalled, mac)
                : Has(message, "tmux too-old") ? Of(TooOld, mac)
                : null);
    }

    private static string Command(bool mac, string verb) =>
        mac ? $"brew {verb} tmux" : $"your package manager (Ubuntu and Debian: sudo apt install {(string.Equals(verb, "reinstall", StringComparison.Ordinal) ? "--reinstall " : string.Empty)}tmux)";

    private static bool Has(string message, string part) => message.Contains(part, StringComparison.Ordinal);
}
