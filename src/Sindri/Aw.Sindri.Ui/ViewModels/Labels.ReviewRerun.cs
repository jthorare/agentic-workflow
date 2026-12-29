using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of "Run failed checks again" (issue 2980).</summary>
internal static partial class Labels
{
    internal const string ReviewRerun = "Run failed checks again";
    internal const string ReviewRerunNone = "GitHub has no failed check here that it can run again. Open it on GitHub.";
    internal const string ReviewRerunUnsure = "GitHub didn't answer, so the checks may or may not be running. Press Reload to look.";
    internal const string ReviewRerunNotSeen = "GitHub hasn't shown the new run yet. Press Reload to look again.";

    internal static string ReviewRerunRefused(IEnumerable<Api.Reviews.ReviewRefusedCheck> refused) =>
        "Not run again: " + string.Join("; ", refused.Select(static r => r.Name + " (" + r.Why + ")")) + ".";

    internal static string ReviewRerunFailed(int count) => count == 1 ? "1 check failed" : count.ToString(CultureInfo.InvariantCulture) + " checks failed";

    internal static string ReviewRerunWaiting(int count) =>
        "Asked GitHub to run " + (count == 1 ? "1 check" : count.ToString(CultureInfo.InvariantCulture) + " checks") + " again. Waiting for the new run.";
}
