using System.Globalization;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Host.Commands;

/// <summary>The text of one 'sindri doctor' row.</summary>
internal static class DoctorText
{
    /// <summary>The row as one line: the verdict, the check, what it found, the fix and how long the check took.</summary>
    /// <param name="check">The row.</param>
    /// <returns>The line, with its line end.</returns>
    internal static string Line(DoctorCheck check) => $"{Word(check.State),-5} {check.Name,-17} {check.Detail}{(check.Fix is null ? string.Empty : $" (fix: {check.Fix})")}{Took(check.ElapsedMs)}\n";

    private static string Took(long? elapsedMs) => elapsedMs switch
    {
        null => string.Empty,
        < 1_000 => string.Create(CultureInfo.InvariantCulture, $" [{elapsedMs} ms]"),
        _ => string.Create(CultureInfo.InvariantCulture, $" [{elapsedMs / 1_000.0:0.0} s]"),
    };

    private static string Word(CheckState state) => state switch
    {
        CheckState.Ok => "ok",
        CheckState.Warn => "warn",
        CheckState.Fail => "fail",
        _ => "?",
    };
}
