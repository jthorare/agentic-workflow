using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// The app's own copy (<see cref="Labels"/>, continued): "Try it" (issue 7050).
/// Ported from Clawban, blood/screens/work/trial.blood and blood/screens/workshop/setup.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal static partial class Labels
{
    /// <summary>The button on a card and in the Workshop.</summary>
    public const string TryIt = "Try it";

    /// <summary>Its accessible name.</summary>
    public const string TryItName = "Try it: run this card's app";

    public const string TryBack = "Back to the card";

    public const string TryApprove = "Approve and start";

    public const string TryCancel = "Cancel";

    public const string TryStop = "Stop";

    public const string TryStopAgain = "Stop again";

    public const string TryStartAgain = "Start again";

    public const string TryLookAgain = "Look again";

    internal const string TryNotConnected = "Sindri is still connecting. Try again in a moment.";

    internal const string TryReading = "Reading how the app starts";

    internal const string TryNoWorktree = "This card has no worktree that Sindri knows.";

    internal const string TryNoFileTitle = "Sindri doesn't know how to start this app";

    internal const string TryNoFileText = "This repo has no workshop file yet (.agentic-workflow/workshop.json or process-compose.yaml).";

    internal const string TryAskTitle = "Start this app?";

    internal const string TryChangedTitle = "The start steps changed";

    internal const string TryAskDetail = "These commands run on this computer. Read them first. An approval holds until a step changes.";

    internal const string TryChangedMeanwhile = "The steps changed while you read them. Read them again.";

    internal const string TryStarting = "Starting the app";

    internal const string TryCancelling = "Cancelling as soon as the start answers.";

    internal const string TryRunning = "Running";

    internal const string TryStoppedTitle = "The app is stopped";

    internal const string TryCrashedTitle = "The app stopped by itself";

    internal const string TryFailedTitle = "The app didn't start";

    internal const string TryErrorTitle = "Sindri couldn't start this app";

    internal const string TryStuckTitle = "Sindri couldn't end the app";

    internal const string TrySettingsChanged = "A settings file the steps read changed.";

    internal const string TryFileMissing = " (that file isn't there)";

    internal static string TrySets(string names) => $" (sets {names})";

    internal const string TryStepOrder = "The steps start in another order.";

    internal const string TryOpens = " · its page opens";

    internal static string TryDoubt(string doubt) => $"Look closer: {doubt}. A yes counts for this commit in this worktree only.";

    internal static string TryInFolder(string folder) => $" · in {folder}";

    internal static string TryReads(string file) => $" · reads {file}";

    internal static string TryEnv(string vars) => $" · env {vars}";

    internal static string TryAfter(string names) => $" · after {names}";

    internal static string TryReadyAt(string path) => $" · ready at {path}";

    internal static string TryStepName(int number, string name) => string.Create(CultureInfo.InvariantCulture, $"{number}. {name}");

    internal static string TryStepNew(string name) => $"New step: {name}.";

    internal static string TryStepChanged(string name, string was) => $"Changed: {name}. It was: {was}";

    internal static string TryStepGone(string name) => $"Gone: {name}.";

    internal static string TryLost(string reason) => $"Sindri didn't answer: {reason}";

    internal static string TryStepState(string state, int? port)
    {
        var words = state switch
        {
            "waiting" => "Waiting",
            "running" => "Starting",
            "ready" => "Ready",
            "done" => "Done",
            "stopped" => "Stopped",
            "failed" => "Failed",
            _ => state,
        };
        return port is { } number ? string.Create(CultureInfo.InvariantCulture, $"{words} · port {number}") : words;
    }
}
