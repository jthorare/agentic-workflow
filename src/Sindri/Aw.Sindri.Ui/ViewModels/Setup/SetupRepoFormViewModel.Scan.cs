using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>The streamed repo scan and folder drop on <see cref="SetupRepoFormViewModel"/> (first-run spec §4.3).</summary>
internal sealed partial class SetupRepoFormViewModel
{
    /// <summary>Repos found by the scan or dropped onto the window, in arrival order.</summary>
    public ObservableCollection<SetupScanRepoViewModel> ScannedRepos { get; } = [];

    /// <summary>True when at least one repo row is listed.</summary>
    public bool HasScannedRepos => ScannedRepos.Count > 0;

    /// <summary>True while a scan is streaming.</summary>
    public bool IsScanning { get; }

    /// <summary>The scan status line ("Scanning ~…", counts, or none found).</summary>
    public string ScanStatusText { get; } = string.Empty;

    /// <summary>True when there is a scan status line to show.</summary>
    public bool HasScanStatus => ScanStatusText.Length > 0;

    /// <summary>The scan refusal or failure in plain words.</summary>
    public string ScanErrorText { get; } = string.Empty;

    /// <summary>True when the last scan failed.</summary>
    public bool HasScanError => ScanErrorText.Length > 0;

    /// <summary>True when GitHub could not be read for pre-ticked known repos.</summary>
    public bool HasKnownFailed { get; }

    /// <summary>The root folder the current or last scan walked.</summary>
    public string ScanRoot { get; } = "~";

    /// <summary>How many scanned or dropped repos are currently ticked.</summary>
    public int TickedCount => ScannedRepos.Count(static r => r.IsTicked && !r.InProfile);

    /// <summary>Footer count of ticked repos.</summary>
    public string SelectionText => Labels.SetupScanSelection(TickedCount, ScannedRepos.Count(static r => !r.InProfile));

    /// <summary>True when at least one scanned or dropped repo can be ticked.</summary>
    public bool HasSelectionText => ScannedRepos.Any(static r => !r.InProfile);

    /// <summary>True while a running scan can be stopped.</summary>
    public bool CanStopScan => IsScanning;

    /// <summary>True when another scan can start.</summary>
    public bool CanRescan => IsAvailable && !IsScanning && !IsSending;

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    /// <summary>Stop scan button text.</summary>
    public string StopScanText => Labels.SetupScanStop;

    /// <summary>Retry scan button text.</summary>
    public string RetryScanText => Labels.SetupScanRetry;

    /// <summary>Look in another folder button text.</summary>
    public string OtherFolderText => Labels.SetupScanOtherFolder;

    /// <summary>Notice when known repos could not be read from GitHub.</summary>
    public string KnownFailedText => Labels.SetupScanKnownFailed;

    /// <summary>Hint for dropping a folder or typing a path.</summary>
    public string DropHintText => Labels.SetupScanDropHint;
#pragma warning restore CA1822, MA0041

    /// <summary>Scans a folder under home for git checkouts.</summary>
    internal Task Scan(string? root, CancellationToken cancellationToken) => throw new NotSupportedException("Setup repo scan is not built yet");

    /// <summary>Cancels a running scan and keeps rows found so far.</summary>
    internal void StopScan() => throw new NotSupportedException("Setup repo scan is not built yet");

    /// <summary>Retries the last scan root.</summary>
    internal Task RetryScan(CancellationToken cancellationToken) => throw new NotSupportedException("Setup repo scan is not built yet");

    /// <summary>Opens the folder picker and restarts the scan from the chosen folder.</summary>
    internal Task LookInAnotherFolder(CancellationToken cancellationToken) => throw new NotSupportedException("Setup repo scan is not built yet");

    /// <summary>Ticks all available repos, or unticks them if all are already ticked.</summary>
    internal void ToggleAll() => throw new NotSupportedException("Setup repo scan is not built yet");

    /// <summary>Adds dropped folder paths as ticked rows.</summary>
    internal void DropFolders(IEnumerable<string> paths) => throw new NotSupportedException("Setup repo scan is not built yet");
}
