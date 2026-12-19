using System.Diagnostics;
using System.Text;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The 'sindri remote' commands the app runs, as argument arrays (never a shell string): the host is ONE argument right after the verb, and a host that
/// could read as an option is refused before anything starts (<see cref="Aw.Sindri.Ui.Platform.RemoteHostName.IsValid"/>).
/// </summary>
internal static class RemoteCommands
{
    /// <summary>'remote connect &lt;host&gt; --json --exit-on-stdin-close': a keeper that ends when the app's pipe closes.</summary>
    /// <param name="host">A valid ssh host.</param>
    /// <returns>The arguments.</returns>
    internal static string[] Connect(string host) => ["remote", "connect", host, "--json", "--exit-on-stdin-close"];

    /// <summary>'remote list --json'.</summary>
    /// <returns>The arguments.</returns>
    internal static string[] List() => ["remote", "list", "--json"];

    /// <summary>'remote disconnect &lt;host&gt; [--forget] --json'.</summary>
    /// <param name="host">A valid ssh host.</param>
    /// <param name="forget">True to remove the host's pairing too.</param>
    /// <returns>The arguments.</returns>
    internal static string[] Disconnect(string host, bool forget) => forget ? ["remote", "disconnect", host, "--forget", "--json"] : ["remote", "disconnect", host, "--json"];

    /// <summary>The start info for one of the commands: output redirected, input held open for a keeper (its closing is the stop), the driver's variables left out.</summary>
    /// <param name="executable">The 'sindri' program.</param>
    /// <param name="arguments">The command's arguments.</param>
    /// <param name="holdInput">True for a keeper: its stdin stays open until the app ends or stops it.</param>
    /// <returns>The start info.</returns>
    internal static ProcessStartInfo Info(string executable, IEnumerable<string> arguments, bool holdInput)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = holdInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return DetachedProcessStarter.Scrub(info);
    }

    /// <summary>A command's first non-empty line: the words and code of its refusal.</summary>
    /// <param name="text">What it printed.</param>
    /// <returns>The line, or empty.</returns>
    internal static string FirstLine(string? text) =>
        (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;

    /// <summary>The code a refusal line starts with ('SND-CLI-003 ...'), or the generic start failure's.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The code.</returns>
    internal static string CodeOf(string line)
    {
        var first = line.Split(' ', 2)[0];
        return first.StartsWith("SND-", StringComparison.Ordinal) ? first.TrimEnd(':') : StartFailure;
    }

    /// <summary>The code of a command that didn't start or failed without a code of its own (the one the detached start uses).</summary>
    internal const string StartFailure = "SND-CLI-002";

    /// <summary>The code of a host the app refused before starting anything.</summary>
    internal const string InvalidHost = "SND-CLI-003";
}
