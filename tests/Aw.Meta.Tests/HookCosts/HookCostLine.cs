using System.Globalization;

namespace Aw.Meta.Tests.HookCosts;

/// <summary>Builds record lines for the tests.</summary>
internal static class HookCostLine
{
    /// <summary>One Claude record line with its line end; <paramref name="wd"/> marks a call the hook's watchdog ended.</summary>
    internal static string Of(string hook, long? us, int rc = 0, long outBytes = 0, long ts = 1795510634, bool skip = false, bool wd = false) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"v":1,"ts":{{ts}},"hook":"{{hook}}","hv":"eeafd73e","provider":"claude","event":"Stop","sid":"s","rc":{{rc}},"us":{{(us is { } micros ? micros.ToString(CultureInfo.InvariantCulture) : "null")}},"out":{{outBytes}},"err":0,"call":"s:1:1"{{(skip ? ",\"skip\":1" : string.Empty)}}{{(wd ? ",\"wd\":1" : string.Empty)}}}""") + "\n";
}
