using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Toast;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The Agents page (continued): Jump (O) brings the session's terminal forward, else copies the command that attaches to it; two separate presses of X stop the selected session, and X removes an ended row with 5 s undo (#3023).</summary>
internal sealed partial class AgentsPageViewModel
{
    internal static TimeSpan StopWindow { get; } = TimeSpan.FromSeconds(2);
    internal static TimeSpan UndoRemoveWindow { get; } = TimeSpan.FromSeconds(5);

    private readonly HashSet<string> _dismissedEnded = new(StringComparer.Ordinal);
    private (string Ref, SessionProcess? Process, DateTimeOffset Until)? _stopArmed;
    private (string Ref, DateTimeOffset Until)? _lastRemoved;
    private bool _xHeld;

    internal Action<ToastMessage>? ShowToast { get; set; }
    public string ActionNotice { get; private set => Set(ref field, value); } = string.Empty;
    public bool HasActionNotice => ActionNotice.Length > 0;
    public bool IsStopArmed => _stopArmed is { } armed && Now < armed.Until;
    public bool CanUndoRemove => _lastRemoved is { } last && Now < last.Until;

    internal async Task<bool> JumpSelected(CancellationToken cancellationToken)
    {
        if (SelectedLive is not { } row)
        {
            return false;
        }
        if (Url is { } url && await ApplyFocus(row, url, await Api.FocusSession(url, row.Row.Provider, row.Row.Id, new SessionFocusBody(row.Row.StartedAt), cancellationToken).ConfigureAwait(true), cancellationToken).ConfigureAwait(true))
        {
            return true;
        }
        return await CopyFallback(FallbackAttach(row), row.HostText.Length > 0 ? row.HostText : row.TitleText, cancellationToken).ConfigureAwait(true);
    }

    internal async Task<bool> StopSelected(CancellationToken cancellationToken)
    {
        if (SelectedLive is not { } row)
        {
            return false;
        }
        var process = ProcessOf(row);
        if (_stopArmed is not { } armed || !IsStopArmed || !string.Equals(armed.Ref, row.Ref, StringComparison.Ordinal) || armed.Process != process)
        {
            _stopArmed = (row.Ref, process, Now + StopWindow);
            OnChanged(nameof(IsStopArmed));
            _ = SetNotice(Labels.AgentsStopConfirm(row.TitleText), toast: false);
            return false;
        }
        _ = DisarmStop();
        return await FinishStop(row, process, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>The X key came up: only then does another X count, so a held key is one press.</summary>
    internal void ReleaseX() => _xHeld = false;

    internal bool RemoveEnded(string sessionRef)
    {
        if (Ended.FirstOrDefault(e => string.Equals(e.Ref, sessionRef, StringComparison.Ordinal) || string.Equals(e.Key, sessionRef, StringComparison.Ordinal)) is not { } target)
        {
            return false;
        }
        var before = WalkKeys();
        _ = _dismissedEnded.Add(target.Ref);
        SetLastRemoved((target.Ref, Now + UndoRemoveWindow));
        Reselect(before);
        _ = SetNotice(Labels.AgentsEndedRemoved(target.TitleText), toast: false);
        ShowToast?.Invoke(new ToastMessage(ActionNotice, () => Task.FromResult(UndoRemoveEnded() ? null : Labels.SessionEnded), CountdownSeconds: (int)UndoRemoveWindow.TotalSeconds, UndoAllowed: () => CanUndoRemove));
        return true;
    }

    internal bool UndoRemoveEnded()
    {
        if (_lastRemoved is not { } last || Now >= last.Until)
        {
            SetLastRemoved(value: null);
            return false;
        }
        _ = _dismissedEnded.Remove(last.Ref);
        SetLastRemoved(value: null);
        _ = SetNotice(string.Empty, toast: false);
        _ = Select("ended/" + last.Ref);
        return true;
    }

    private async Task<bool> FinishStop(SessionRowViewModel row, SessionProcess? process, CancellationToken ct)
    {
        var url = Url;
        var status = stopper is not null && url is not null && process is not null ? await stopper.Stop(url, row.Row.Provider, row.Row.Id, process, ct).ConfigureAwait(true) : 0;
        if (url is not null && status is (>= 200 and < 300) or 404 or 409)
        {
            _ = Read(url, ct);
        }
        if (status is >= 200 and < 300)
        {
            return SetNotice(Labels.AgentsStopped(row.TitleText), toast: true);
        }
        _ = SetNotice(status == 409 ? Labels.AgentsSessionChanged : Labels.TerminalStopFailed, toast: true);
        return false;
    }

    private bool PressX()
    {
        if (_xHeld)
        {
            return true;
        }
        _xHeld = true;
        if (SelectedLive is null)
        {
            return SelectedEnded is { } ended && RemoveEnded(ended.Ref);
        }
        _ = StopSelected(CancellationToken.None);
        return true;
    }

    private bool CancelStop() => IsStopArmed && DisarmStop() && SetNotice(string.Empty, toast: false);

    private bool DisarmStop(string? nextKey = null)
    {
        if (_stopArmed is null || (nextKey is not null && string.Equals(SelectedKey, nextKey, StringComparison.Ordinal)))
        {
            return false;
        }
        _stopArmed = null;
        OnChanged(nameof(IsStopArmed));
        return true;
    }

    private void SetLastRemoved((string Ref, DateTimeOffset Until)? value)
    {
        _lastRemoved = value;
        OnChanged(nameof(CanUndoRemove));
        if (_list is { } list)
        {
            ShowEnded(list);
        }
    }

    private static SessionProcess? ProcessOf(SessionRowViewModel row) =>
        row.Row is { Pid: { } pid, StartTicks: { } ticks } ? new SessionProcess(pid, ticks) : null;

    private Task<bool> ApplyFocus(SessionRowViewModel row, Uri url, Result<SessionFocusResult> answer, CancellationToken ct) =>
        answer.IsSuccess
            ? (string.Equals(answer.Value.Outcome, "copy", StringComparison.Ordinal) ? CopyFallback(CopyFor(row, answer.Value.Copy), answer.Value.Text, ct) : Task.FromResult(SetNotice(answer.Value.Text, toast: true)))
            : Task.FromResult(ApplyFocusError(url, answer.Error.Code, ct));

    private bool ApplyFocusError(Uri url, string code, CancellationToken ct)
    {
        if (code is not ("SND-SESSION-404" or "SND-SESSION-409"))
        {
            return false;
        }
        var conflict = string.Equals(code, "SND-SESSION-409", StringComparison.Ordinal);
        _ = conflict ? Read(url, ct) : Task.CompletedTask;
        return SetNotice(conflict ? Labels.AgentsSessionChanged : Labels.SessionEnded, toast: true);
    }

    private async Task<bool> CopyFallback(string command, string reason, CancellationToken ct)
    {
        _ = await Clipboard.SetText(command, ct).ConfigureAwait(true);
        return SetNotice(Labels.AgentsJumpCopied(reason), toast: true);
    }

    private bool SetNotice(string text, bool toast)
    {
        ActionNotice = text;
        OnChanged(nameof(HasActionNotice));
        if (toast)
        {
            ShowToast?.Invoke(new ToastMessage(text));
        }
        return true;
    }
    private static string CopyFor(SessionRowViewModel row, IReadOnlyList<string>? argv) => argv is { Count: > 0 } ? FormatArgv(argv) : FallbackAttach(row);
    private static string FallbackAttach(SessionRowViewModel row) => row.Row.Host.Session is { Length: > 0 } s ? FormatArgv(["tmux", "attach", "-t", "=" + s]) : row.Focus.Cli;
    private static string FormatArgv(IReadOnlyList<string> argv) => string.Join(' ', argv.Select(Quote));
    private static string Quote(string p) => p.Length > 0 && p.All(static c => char.IsAsciiLetterOrDigit(c) || "/._-:%@".Contains(c, StringComparison.Ordinal)) ? p : "'" + p.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
