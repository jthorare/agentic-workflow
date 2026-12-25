using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The Not running page's start states (first-run spec §4.1).</summary>
internal static partial class Labels
{
    /// <summary>The sentence under "Sindri isn't running", before any start.</summary>
    internal const string StartSentence = "Start it and Home loads your reviews, runs and messages. This takes about 10 seconds.";

    /// <summary>The sentence under "Sindri isn't running" on a page other than Home: it names the page (#3719).</summary>
    /// <param name="pageName">The page's name.</param>
    /// <returns>The sentence.</returns>
    internal static string StartSentenceFor(string pageName) => "Start it and " + pageName + " loads. This takes about 10 seconds.";

    /// <summary>The Start Sindri button.</summary>
    internal const string StartSindri = "Start Sindri";

    /// <summary>The Unreadable banner's button.</summary>
    internal const string RestartSindri = "Restart Sindri";

    /// <summary>The state while the old Sindri ends.</summary>
    internal const string RestartingSindri = "Restarting Sindri…";

    /// <summary>Sindri refused the restart. Its own sentence for open runs names commands to type, so the app says it in its words.</summary>
    internal static string RestartRefused(Error error) => string.Equals(error.Code, "SND-SETUP-009", StringComparison.Ordinal)
        ? "Runs are still open. Restart again when they have ended."
        : error.Code + ": " + error.Message;

    /// <summary>The old serve didn't end in time.</summary>
    internal static string StillStopping(int pid) => string.Create(CultureInfo.InvariantCulture, $"The old Sindri still runs (pid {pid}), so nothing was started. End it, then press Retry.");

    /// <summary>The stuck card once the old process has ended by itself or by hand.</summary>
    internal const string OldEnded = "The old Sindri has ended. Press Retry.";

    /// <summary>The command that ends a process that answers nothing: 'sindri stop' can't reach it.</summary>
    internal static string EndProcess(int pid) => string.Create(CultureInfo.InvariantCulture, $"kill {pid}");

    /// <summary>The state while the app waits for Sindri.</summary>
    internal const string StartingSindri = "Starting Sindri…";

    /// <summary>The Retry button after a start didn't answer.</summary>
    internal const string Retry = "Retry";

    /// <summary>A second serve was refused.</summary>
    internal const string AlreadyStarting = "Sindri is already starting on this machine.";

    /// <summary>A broken install: no 'sindri' beside the app.</summary>
    internal const string NotInstalled = "The Sindri program isn't installed next to this app.";

    /// <summary>The broken install's details.</summary>
    internal const string InstallDetails = "scripts/install-cs.sh --link";

    /// <summary>When serve.log holds no error line.</summary>
    internal const string NoErrorLine = "no error line in the log";

    /// <summary>Sindri didn't answer: the log's last error line follows.</summary>
    internal static string DidntStart(string error) => "Sindri didn't start: " + error + ".";

    /// <summary>The started program ended: the log's last error line and its exit code.</summary>
    internal static string DidntStartExit(string error, int code) => string.Create(CultureInfo.InvariantCulture, $"Sindri didn't start: {error} (exit code {code}).");

    /// <summary>The details of a start that didn't answer: the log and the manual command.</summary>
    internal static string StartDetails(string log) => log + " · sindri serve";
}
