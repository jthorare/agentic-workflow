using System.Globalization;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;

namespace Aw.Sindri.Host.Commands;

/// <summary>The text lines of 'sindri doctor'.</summary>
internal static class DoctorText
{
    private const int Named = 3;

    /// <summary>The row as one line: the verdict, the check, what it found, the fix and how long the check took.</summary>
    /// <param name="check">The row.</param>
    /// <returns>The line, with its line end.</returns>
    internal static string Line(DoctorCheck check) => $"{Word(check.State),-5} {check.Name,-17} {check.Detail}{(check.Fix is null ? string.Empty : $" (fix: {check.Fix})")}{Took(check.ElapsedMs)}\n";

    /// <summary>The line about a wait: the checks that still run and for how long, the first three by name.</summary>
    /// <param name="checks">The checks, the one that started first in front.</param>
    /// <returns>The line, with its line end.</returns>
    internal static string StillGoing(IReadOnlyList<RunningCheck> checks)
    {
        var named = string.Join(", ", checks.Take(Named).Select(static check => string.Create(CultureInfo.InvariantCulture, $"{check.Name} {check.For.TotalSeconds:0} s")));
        var more = checks.Count > Named ? string.Create(CultureInfo.InvariantCulture, $", and {checks.Count - Named} more") : string.Empty;
        return $"still going: {named}{more}\n";
    }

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
