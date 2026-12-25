using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Linear;

// A failed list read (#5259): why it failed, the line and Retry, and what stays on screen.
internal sealed partial class LinearWorkViewModel
{
    /// <summary>Why the last list read failed (#5259); None after a read that answered.</summary>
    internal LinearReadProblem ReadProblem { get; private set; }

    /// <summary>True when the page shows the failed read's line with Retry: every failed read but an older Sindri's, which has its own line.</summary>
    public bool ShowsReadProblem { get; private set => Set(ref field, value); }

    /// <summary>The failed read's line: that Sindri isn't answering, or why the read failed, with the code; empty otherwise.</summary>
    public string ReadProblemText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The failed read's line and its Retry are about to go: the view asks what holds focus while the button still shows.</summary>
    internal event EventHandler? ReadLineLeaving;

    private void LeaveReadLine()
    {
        if (ShowsReadProblem)
        {
            ReadLineLeaving?.Invoke(this, EventArgs.Empty);
        }
    }

    // The list read of the last round failed: the page says no all-clear and no "no match" beside it.
    private bool ListFailed => ReadProblem != LinearReadProblem.None;

    // Only a "Show more" failed, so the rows shown are those of a good full read: the next "Show more" that works takes the line away.
    private bool _onlyMoreFailed;

    // The last read failed. A bare 404 is an older Sindri that needs a restart; nothing answering is "isn't answering"; a refusal with one of Sindri's
    // codes, and a call past its deadline, come from a Sindri that is there, and say their own reason (#5259).
    private void Unanswered(Error error, bool more = false)
    {
        _onlyMoreFailed = more && (!ListFailed || _onlyMoreFailed);
        var problem = Classify(error);
        if (problem == LinearReadProblem.Older)
        {
            ReadProblem = problem;
            SindriOlder();
            UnreadWhereNoRow(line: string.Empty);   // its own line says why: no second one, and no "none assigned" or count beside it
        }
        else
        {
            ReadFailed(problem, error);
        }

        OnChanged(nameof(ShowsNoMatch));
        ChoicesFailureChanged();
        Notify();   // the card's all-clear goes while the list read beside it failed
    }

    private static LinearReadProblem Classify(Error error) =>
        OlderSindri.IsNotServed(error) ? LinearReadProblem.Older
        : SindriApiReads.IsNotAnswering(error) && !SindriUiErrors.IsDeadline(error) ? LinearReadProblem.Unreachable
        : LinearReadProblem.Refused;

    // A read answered: the line, its time and Retry go.
    private void ClearReadProblem()
    {
        LeaveReadLine();
        (_onlyMoreFailed, IsSindriDown, IsSindriOlder, AsOfText) = (false, false, false, string.Empty);
        (ReadProblem, ShowsReadProblem, ReadProblemText) = (LinearReadProblem.None, false, string.Empty);
        ChoicesFailureChanged();
    }

    // The running Sindri is reachable but has no Linear routes: one line for the page, never "isn't answering".
    private void SindriOlder()
    {
        LeaveReadLine();
        IsLoading = false;
        (IsSindriOlder, IsSindriDown, AsOfText) = (true, false, string.Empty);
        (ShowsReadProblem, ReadProblemText) = (false, string.Empty);
        OnChanged(nameof(IsLoading));
        OnChanged(nameof(OlderText));
    }

    // The last read failed: the rows and the filters stay, marked with the time of the last good read. With no row to keep, a line stands where the rows go,
    // so neither "none assigned" nor an empty panel stands beside the failure. A failed "Show more" leaves a good full read's words as they are.
    private void ReadFailed(LinearReadProblem problem, Error error)
    {
        IsLoading = false;
        ReadProblem = problem;
        (IsSindriDown, IsSindriOlder) = (problem == LinearReadProblem.Unreachable, false);
        OnChanged(nameof(OlderText));
        ReadProblemText = problem == LinearReadProblem.Unreachable ? Labels.LinearSindriDown : Labels.LinearReadRefused(Labels.LinearReadReason(error));
        ShowsReadProblem = true;
        AsOfText = _list is not null && _lastGood is { } at ? Labels.LinearAsOf(Clock(at)) : string.Empty;
        UnreadWhereNoRow(Labels.LinearListUnread);
        OnChanged(nameof(IsLoading));
    }

    // With no row, the failed read's line (or none) takes the place of what stood there. A failed "Show more" leaves a good read's words.
    private void UnreadWhereNoRow(string line)
    {
        if (Mine.Rows.Count == 0 && !_onlyMoreFailed)
        {
            Mine.Unread(line);
        }
    }
}
