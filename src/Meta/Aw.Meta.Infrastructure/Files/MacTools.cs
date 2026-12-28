using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>Runs one of the macOS tools (sysctl, vm_stat, ps, lsof, kill) through the command runner and returns all of its output (ps lists far more than the runner's default tail), or AW-META-010 naming the tool and why.</summary>
internal static class MacTools
{
    /// <summary>
    /// How many characters of a tool's output are kept: 16 MiB, about thirty times what "ps -axww" prints for a busy machine
    /// (a few thousand processes with long command lines, well under 1 MiB). Output that reaches it is refused, because the runner keeps only the end and the start would be missing.
    /// </summary>
    internal const int OutputCharacterCap = 16 * 1024 * 1024;

    /// <summary>How many characters of a tool's stderr go into an error message.</summary>
    internal const int StderrCharacterCap = 300;

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    /// <summary>Runs a tool and returns all of its output.</summary>
    /// <param name="runner">The command runner.</param>
    /// <param name="argv">The tool and its arguments.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="exit1WithOutputIsUsable">True for a tool (lsof) that exits 1 when it could not read some of what it lists: exit 1 with output is then an answer.</param>
    /// <param name="keepLine">When set, only the output lines it accepts are kept, and the cap counts those.</param>
    /// <returns>The output, or AW-META-010 (also when the output reached the cap or was cut off: a part would be missing).</returns>
    internal static async ValueTask<Result<string>> Output(ICommandRunner runner, IReadOnlyList<string> argv, CancellationToken cancellationToken, bool exit1WithOutputIsUsable = false, Func<string, bool>? keepLine = null)
    {
        var ran = await runner.Run(new CommandRequest(argv, _timeout) { TailCharacters = OutputCharacterCap, KeepStdoutLine = keepLine }, cancellationToken).ConfigureAwait(false);
        var tool = string.Join(' ', argv);
        if (ran.IsError)
        {
            return MetaErrors.HostUnreadable.With($"unavailable on macOS: {tool} could not be run ({ran.Error.Message})");
        }

        if (ran.Value.Stdout.Length >= OutputCharacterCap)
        {
            return MetaErrors.HostUnreadable.With($"unavailable on macOS: {Path.GetFileName(argv[0])} output over the cap");
        }

        if (Refusal(tool, ran.Value, exit1WithOutputIsUsable) is { } refused)
        {
            return MetaErrors.HostUnreadable.With("unavailable on macOS: " + refused);
        }

        return ran.Value.Stdout;
    }

    // Why a finished tool's output is no answer, or null when it is one.
    private static string? Refusal(string tool, CommandResult ran, bool exit1WithOutputIsUsable)
    {
        if (ran.TimedOut)
        {
            return $"{tool} timed out: {Clip(ran.Stderr.Trim())}";
        }

        if (ran.StdoutCut)
        {
            return $"the output of {tool} was cut off";
        }

        // exit 1 is an answer only without a message: lsof -w says nothing about what it could not read, so a message is a failure
        var usableExit = ran.ExitCode == 0 || (exit1WithOutputIsUsable && ran.ExitCode == 1 && ran.Stdout.Length > 0 && ran.Stderr.Length == 0);
        return usableExit ? null : string.Create(CultureInfo.InvariantCulture, $"{tool} exited {ran.ExitCode}: {Clip(ran.Stderr.Trim())}");
    }

    /// <summary>Cuts a tool's stderr to <see cref="StderrCharacterCap"/> characters, marking the cut.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, or its start and a marker.</returns>
    internal static string Clip(string text) => text.Length <= StderrCharacterCap ? text : text[..StderrCharacterCap] + "... (truncated)";
}
