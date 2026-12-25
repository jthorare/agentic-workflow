using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Toast;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The Agents page (continued): Jump (O) brings the session's terminal forward, else copies the command that attaches to it (#3023).</summary>
internal sealed partial class AgentsPageViewModel
{
    internal Action<ToastMessage>? ShowToast { get; set; }
    public string ActionNotice { get; private set => Set(ref field, value); } = string.Empty;
    public bool HasActionNotice => ActionNotice.Length > 0;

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
