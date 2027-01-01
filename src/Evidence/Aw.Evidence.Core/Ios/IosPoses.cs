using Aw.Evidence.Core.Geometry;

namespace Aw.Evidence.Core.Ios;

/// <summary>The names and sizes of the poses.</summary>
public static class IosPoses
{
    /// <summary>Every pose, in capture order.</summary>
    public static IReadOnlyList<IosPose> All { get; } = [IosPose.Closed, IosPose.Open];

    /// <summary>The screen's size in points (.agents/rules/iphone-duo.md "The two screens").</summary>
    /// <param name="pose">The pose.</param>
    /// <returns>466x678 closed, 951x669 open.</returns>
    public static ViewportSize SizeOf(IosPose pose) => pose == IosPose.Closed ? new ViewportSize(466, 678) : new ViewportSize(951, 669);

    /// <summary>The pose's name, as the command line and the files write it.</summary>
    /// <param name="pose">The pose.</param>
    /// <returns>'closed' or 'open'.</returns>
    public static string NameOf(IosPose pose) => pose == IosPose.Closed ? "closed" : "open";

    /// <summary>Reads the --poses value.</summary>
    /// <param name="text">Names separated by commas; null for every pose.</param>
    /// <returns>The poses in capture order, or null when a name is unknown or none is given.</returns>
    public static IReadOnlyList<IosPose>? Parse(string? text)
    {
        if (text is null)
        {
            return All;
        }

        var names = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return names.Length > 0 && names.All(static n => All.Any(p => string.Equals(NameOf(p), n, StringComparison.Ordinal)))
            ? [.. All.Where(p => names.Contains(NameOf(p), StringComparer.Ordinal))]
            : null;
    }
}
