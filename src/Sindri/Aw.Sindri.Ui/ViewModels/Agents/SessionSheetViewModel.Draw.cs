using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>What an answer becomes on the sheet (<see cref="SessionSheetViewModel"/>, continued): the words of the fields, the host, the history and the pending Focus.</summary>
internal sealed partial class SessionSheetViewModel
{
    private Func<string, CancellationToken, Task<Result<CommandAcceptedView>>>? _sendFocus;

    // A host adapter can supply a sender independently of the catalog. The current desktop has none.
    internal void SetFocusSender(Func<string, CancellationToken, Task<Result<CommandAcceptedView>>> sender)
    {
        _sendFocus = sender;
        DrawFocus();
    }

    private bool HostCanFocus { get; set; }

    internal Task FocusTerminal(CancellationToken cancellationToken) =>
        IsFocusEnabled && Focus is { } focus ? focus.Press(cancellationToken) : Task.CompletedTask;

    private void Draw(SessionView view)
    {
        var session = view.Session;
        Ref = session.Ref;
        HostCanFocus = session.Focus.Possible;
        Heading = SessionPresentation.Title(session, view.Cwd);
        DrawDirectory(view);
        StateLine = StateWords(session);
        Fields = Listed([
            (Labels.ItemRepo, session.Repo),
            (Labels.SheetWorktree, session.Worktree),
            (Labels.SheetLane, session.Lane is { } lane ? lane.Team + " / " + lane.Lane : null),
            (Labels.SheetLaunch, session.LaunchId),
            .. StepFields(session),
            (Labels.SheetStarted, session.StartedAt is { } started ? Labels.SheetTime(started) : null),
            (Labels.SheetSince, session.Since == DateTimeOffset.MinValue ? null : Labels.SheetTime(session.Since)),
            (Labels.SheetStateSource, Detection(session.StateSource)),
            (Labels.CellProcess, session.Pid is { } pid ? Number(pid) : null),
            (Labels.SheetWorkingDirectory, view.Cwd)]);
        HostFields = HostDetails(session.Host);
        var history = view.StateHistory ?? [];
        History = [.. history.Select((entry, i) => new StateHistoryEntryViewModel(SessionChips.For(entry.State), EntryWords(entry, isNow: i == history.Count - 1), IsNow: i == history.Count - 1))];
        (IsEnded, EndedText, EndedDetail, ProblemText, Note) = (false, string.Empty, string.Empty, string.Empty, string.Empty);
        Phase = FramePhase.Shown;
        DrawSections(session);
        DrawHeader(session);
        DrawPick(view.ModelPick);
        DrawSandbox(session);
        DrawFocus();
    }

    private static List<SessionFieldViewModel> HostDetails(SessionHostView host)
    {
        var label = SessionPresentation.Host(host);
        return Listed(
            (Labels.SheetShownIn, label),
            (Labels.SheetTerminal, host.Terminal is { Length: > 0 } terminal && !label.Contains(terminal, StringComparison.OrdinalIgnoreCase) ? terminal : null),
            (Labels.SheetSocketKind, host.SocketKind),
            (Labels.SheetTmuxSession, host.Session),
            (Labels.SheetPane, host.Pane),
            (Labels.SheetSocket, host.Socket),
            (Labels.SheetAttachedClients, host.AttachedClients is { } clients ? Number(clients) : null));
    }

    // StateSource.Record is Claude's own status, independent of the fleet hook.
    private static string? Detection(string source) => source switch
    {
        "record" => "Reported by Claude Code",
        "hook" => "From the session’s hook",
        "transcript" => "Estimated from the last transcript update",
        _ => null,
    };

    private static string SourceName(string source) => source switch
    {
        "record" => "Session record",
        "hook" => "Session hook",
        "transcript" => "Session transcript",
        _ => source,
    };

    private static List<SessionFieldViewModel> Listed(params (string Label, string? Value)[] fields) =>
        [.. fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).Select(f => new SessionFieldViewModel(f.Label, f.Value!))];   // why: filtered to non-blank above

    private static string StateWords(SessionRowView session)
    {
        var words = new List<string> { SessionChips.For(session.State).Word };
        if (session.Estimated)
        {
            words.Add(Labels.SheetEstimated);
        }

        if (session.Asking is { } asking)
        {
            words.Add(asking.Reason);
            if (!string.IsNullOrEmpty(asking.Tool))
            {
                words.Add(asking.Tool);
            }
        }

        return string.Join(" · ", words);
    }

    private static string EntryWords(StateHistoryEntryView entry, bool isNow)
    {
        var words = new List<string>();
        if (!string.IsNullOrEmpty(entry.Reason))
        {
            words.Add(entry.Reason);
        }

        words.Add(Labels.SheetTime(entry.At));
        if (isNow)
        {
            words.Add(Labels.SheetNow);
        }

        words.Add(SourceName(entry.Source));
        return string.Join(" · ", words);
    }

    private Func<CancellationToken, Task<Result<CommandAcceptedView>>>? FocusSender(string reference) =>
        _catalog?.IsReady("FocusSession") == true && _sendFocus is { } sender && HostCanFocus && reference.Length > 0
            ? token => sender(reference, token) : null;

    // Focus is the catalog's control, drawn pending until the send exists (U11a-f): a ready row with no sender reads as pending too, so the sheet never shows a dead button.
    private void DrawFocus()
    {
        Focus = _catalog?.On("FocusSession", Ref, FocusSender(Ref));
        OnChanged(nameof(IsFocusEnabled));
        if (Focus is not { } focus)
        {
            (FocusLine, FocusCli) = (string.Empty, string.Empty);
            return;
        }

        var cli = focus.Cli.Replace("<ref>", Ref, StringComparison.Ordinal);
        FocusCli = ControlViewModel.Safe(cli) && Ref.Length > 0 ? cli : string.Empty;
        FocusLine = FocusCli.Length > 0 ? Labels.FocusSoon + " · " + FocusCli : string.Empty;
        FocusName = Labels.FocusName;
    }
}
