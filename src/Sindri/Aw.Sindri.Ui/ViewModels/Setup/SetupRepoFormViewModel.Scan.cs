using System.Collections.ObjectModel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>The streamed repo scan, folder drop, and multi-repo add on <see cref="SetupRepoFormViewModel"/> (first-run spec §4.3).</summary>
internal sealed partial class SetupRepoFormViewModel
{
    private static readonly string[] _scanAll = [nameof(HasScannedRepos), nameof(IsScanning), nameof(ScanStatusText), nameof(HasScanStatus), nameof(ScanErrorText), nameof(HasScanError), nameof(HasKnownFailed), nameof(ScanRoot), nameof(TickedCount), nameof(SelectionText), nameof(HasSelectionText), nameof(CanStopScan), nameof(CanScanAgain), nameof(CanRescan), nameof(CanAdd), nameof(AddText)];
    private Action? _cancelScan;
    private int _scanId;
    private bool _hasScanned;

    public ObservableCollection<SetupScanRepoViewModel> ScannedRepos { get; } = [];
    public bool HasScannedRepos => ScannedRepos.Count > 0;
    public bool IsScanning { get; private set; }
    public string ScanStatusText { get; private set; } = string.Empty;
    public bool HasScanStatus => ScanStatusText.Length > 0;
    public string ScanErrorText { get; private set; } = string.Empty;
    public bool HasScanError => ScanErrorText.Length > 0;
    public bool HasKnownFailed { get; private set; }
    public string ScanRoot { get; private set; } = "~";
    public int TickedCount => ScannedRepos.Count(static r => r.IsTicked && !r.InProfile);
    public string SelectionText => Labels.SetupScanSelection(TickedCount, ScannedRepos.Count(static r => !r.InProfile));
    public bool HasSelectionText => ScannedRepos.Any(static r => !r.InProfile);
    public bool CanStopScan => IsScanning;
    public bool CanScanAgain => !IsScanning && !HasScanError;
    public bool CanRescan => IsAvailable && !IsScanning && !IsSending;

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    public string StopScanText => Labels.SetupScanStop;
    public string ScanAgainText => Labels.SetupScanAgain;
    public string RetryScanText => Labels.SetupScanRetry;
    public string OtherFolderText => Labels.SetupScanOtherFolder;
    public string KnownFailedText => Labels.SetupScanKnownFailed;
#pragma warning restore CA1822, MA0041

    internal async Task Scan(string? root, CancellationToken cancellationToken)
    {
        if (!IsAvailable || _url() is not { } url) { return; }
        (_hasScanned, var scan) = (true, ++_scanId);
        _cancelScan?.Invoke();
        using var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        void Cancel() => CancelQuietly(current);
        Action cancel = Cancel;   // one delegate: the compare at the end needs the same one
        (_cancelScan, ScanRoot) = (cancel, string.IsNullOrWhiteSpace(root) ? "~" : root.Trim());
        ScannedRepos.Clear();
        FinishScan(Labels.SetupScanning(ScanRoot, 0), error: string.Empty, knownFailed: false, scanning: true);
        try { await StreamScan(url, root, scan, current.Token).ConfigureAwait(true); }
        catch (OperationCanceledException) when (current.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            if (scan == _scanId) { FinishScan(Labels.SetupScanStopped(ScannedRepos.Count), error: string.Empty, knownFailed: false); }
        }
        finally
        {
            _ = Interlocked.CompareExchange(ref _cancelScan, value: null, comparand: cancel);
            if (scan == _scanId && IsScanning) { FinishScan(Labels.SetupScanStopped(ScannedRepos.Count), error: string.Empty, knownFailed: false); }
        }
    }

    internal void StopScan()
    {
        if (!IsScanning) { return; }
        _scanId++;   // a row already on the wire is not taken
        _cancelScan?.Invoke();
        FinishScan(Labels.SetupScanStopped(ScannedRepos.Count), error: string.Empty, knownFailed: false);
    }

    internal Task ScanAgain(CancellationToken cancellationToken) => RetryScan(cancellationToken);

    internal Task RetryScan(CancellationToken cancellationToken) => Scan(string.Equals(ScanRoot, "~", StringComparison.Ordinal) ? null : ScanRoot, cancellationToken);

    internal async Task LookInAnotherFolder(CancellationToken cancellationToken)
    {
        if (await _folders.Pick(Labels.SetupScanFolderTitle, cancellationToken).ConfigureAwait(true) is { } chosen && !string.IsNullOrWhiteSpace(chosen)) { await Scan(chosen, cancellationToken).ConfigureAwait(true); }
    }

    private bool TypedBesideTicked => Typed is { Length: > 0 } typed && !ScannedRepos.Any(r => r.IsTicked && string.Equals(r.Path, typed, StringComparison.Ordinal));

    private string Typed => Path.Trim() is { Length: > 1 } t ? t.TrimEnd('/', '\\') : Path.Trim();

    // A folder typed beside ticked rows is added with them: it becomes a ticked row, where its own outcome shows.
    private void TickTyped()
    {
        if (Typed is not { Length: > 0 } path) { return; }
        if (ScannedRepos.FirstOrDefault(r => string.Equals(r.Path, path, StringComparison.Ordinal)) is { } existing) { existing.SetTicked(value: true); }
        else { ScannedRepos.Add(new SetupScanRepoViewModel(new RepoScanRowView(path, Host: null, Slug: null, Known: false, InProfile: false, Worktrees: 0), () => IsSending, OnRowTickChanged, ticked: true)); }
        Path = string.Empty;
        Notify(_scanAll);
    }

    private void EnsureScanned() { if (!_hasScanned && !_done && IsAvailable && _url() is not null) { _ = Scan(root: null, CancellationToken.None); } }

    private async Task StreamScan(Uri url, string? root, int scan, CancellationToken cancellationToken)
    {
        await foreach (var line in _api.ScanRepos(url, root, depth: null, cancellationToken).ConfigureAwait(true))
        {
            if (scan != _scanId) { return; }
            if (line.IsError) { FinishScan(status: string.Empty, error: Labels.SetupScanRefusal(line.Error.Code) ?? Labels.SetupScanFailed, knownFailed: false); return; }
            ApplyScanLine(line.Value);
        }

        // No closing line: the answer was cut off, so the list may be short.
        if (scan == _scanId && IsScanning) { FinishScan(status: string.Empty, error: Labels.SetupScanFailed, knownFailed: false); }
    }

    private void ApplyScanLine(RepoScanLineView line)
    {
        if (line.Row is { } row)
        {
            if (!ScannedRepos.Any(r => string.Equals(r.Path, row.Path, StringComparison.Ordinal))) { ScannedRepos.Add(new SetupScanRepoViewModel(row, () => IsSending, OnRowTickChanged)); }
            FinishScan(Labels.SetupScanning(ScanRoot, ScannedRepos.Count), error: string.Empty, knownFailed: false, scanning: true);
        }
        else if (line.End is { } end)
        {
            var repos = Math.Max(end.Repos, ScannedRepos.Count);
            FinishScan(repos == 0 ? Labels.SetupScanNone(ScanRoot) : Labels.SetupScanDone(ScanRoot, end.Folders, repos), error: string.Empty, knownFailed: end.KnownFailed);
        }
    }

    // One job at a time: two AddRepo jobs at once would both write the profile.
    private async Task AddTicked(CancellationToken cancellationToken)
    {
        SetupScanRepoViewModel[] chosen = [.. ScannedRepos.Where(static r => r.IsTicked && !r.InProfile)];
        SendingText = AddText;
        Sending(on: true);
        var (added, failed) = (0, 0);
        string? unfinished = null;   // the note when a job gave no result: nothing after it is sent
        try
        {
            foreach (var row in chosen)
            {
                row.SetError(string.Empty);
                var written = await _writes.Run((url, token) => _api.AddRepo(url, new AddRepoRequest(row.Path), token), cancellationToken).ConfigureAwait(true);
                if (written.State == ProfileWriteState.Applied) { row.MarkAdded(); added++; continue; }
                if (string.Equals(written.Code, ProfileWriteFlow.TimedOut, StringComparison.Ordinal))
                {
                    row.SetError(Labels.SetupRepoStillAdding);
                    unfinished = Labels.SetupReposUnfinished(added, failed, row.Path, [.. chosen.SkipWhile(r => r != row).Skip(1).Select(static r => r.Path)]);
                    break;
                }

                failed++;
                row.SetError(Labels.SetupRefusal(written.Code ?? string.Empty) ?? Labels.SetupRepoFailed);
            }
        }
        finally
        {
            SendingText = null;
            Sending(on: false);
            Notify(_scanAll);
            if (unfinished is not null) { _started(unfinished); }
            else if (added > 0) { _started(AddedNote(added, failed)); }
        }
    }

    private void FinishScan(string status, string error, bool knownFailed, bool scanning = false) { (IsScanning, ScanStatusText, ScanErrorText, HasKnownFailed) = (scanning, status, error, knownFailed); Notify(_scanAll); }
    private void OnRowTickChanged() => Notify(nameof(TickedCount), nameof(SelectionText), nameof(HasSelectionText), nameof(CanAdd), nameof(AddText));
    private static string AddedNote(int added, int failed) =>
        failed > 0 ? Labels.SetupReposAddingPartial(added, failed) : added == 1 ? Labels.SetupRepoAdding : Labels.SetupReposAdding(added);
    private static void CancelQuietly(CancellationTokenSource source) { try { source.Cancel(); } catch (ObjectDisposedException) { } }
}
