using Aw.Kernel;
using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Test run button, a test run's page and the untested-Activate confirm (#3200, Workflows page spec §5). Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The button that starts a fenced test run.</summary>
    internal const string WfTestRun = "Test run";

    /// <summary>The button's words while its call is on the way.</summary>
    internal const string WfTestBusy = "Testing…";

    /// <summary>The menu item that lets prompt steps call the model.</summary>
    internal const string WfTestWithModel = "Test with model";

    /// <summary>The note under the fenced menu item.</summary>
    internal const string WfTestFencedNote = "Nothing runs for real.";

    /// <summary>The note under the with-model menu item.</summary>
    internal const string WfTestModelNote = "Prompt steps call the model; nothing else runs for real.";

    /// <summary>The arrow's accessible name.</summary>
    internal const string WfTestMenu = "Test run options";

    /// <summary>The note when a test run was refused or failed: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfTestRefused(Error error) => "Couldn't start a test run. " + InstanceRefused(error);

    /// <summary>The note when Sindri did not answer a test run's start: it may have started.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfTestUnsure(Error error) => "Sindri didn't answer, so the test run may have started. " + InstanceRefused(error);

    /// <summary>A test run's page title: "test N", N counted from 1 (spec §3.2: test 1 is occurrence 1,000,000,000).</summary>
    /// <param name="runId">The run's id, such as "morning-check@1:1000000002".</param>
    /// <returns>The title, or the id when it has no number.</returns>
    internal static string WfRunTitle(string runId) =>
        long.TryParse(runId[(runId.LastIndexOf(':') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var occurrence) && occurrence >= TestBand
            ? string.Create(CultureInfo.InvariantCulture, $"test {occurrence - TestBand + 1}")
            : runId;

    private const long TestBand = 1_000_000_000;

    /// <summary>The header's tested fact after a passing test.</summary>
    /// <param name="mode">"fenced", "model" or "agents".</param>
    /// <returns>The words.</returns>
    internal static string WfTestedFact(string mode) => mode switch
    {
        "model" => "Passed (With model)",
        "agents" => "Passed (With model and agents)",
        _ => "Passed (Fenced)",
    };

    /// <summary>The header's tested fact for a revision with no passing test.</summary>
    internal const string WfNotTested = "Not tested";

    /// <summary>The confirm's sentence on Activate for an untested revision.</summary>
    internal const string WfActivateUntested = "Not tested yet. Activate anyway?";

    /// <summary>The confirm's yes button.</summary>
    internal const string WfActivateAnyway = "Activate anyway";

    /// <summary>The confirm's second button: it runs the fenced test.</summary>
    internal const string WfTestRunFirst = "Test run first";

    /// <summary>The confirm's cancel button.</summary>
    internal const string WfActivateCancel = "Cancel";

    /// <summary>The keys line under the confirm.</summary>
    internal const string WfActivateKeys = "Enter activates, Esc cancels.";

    /// <summary>The tab of a node's "would have" rows on a test run's page.</summary>
    internal const string WfWouldHeading = "Would have";
}
