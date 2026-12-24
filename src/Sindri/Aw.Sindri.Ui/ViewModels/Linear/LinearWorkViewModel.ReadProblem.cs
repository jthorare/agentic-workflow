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

    /// <summary>The failed read's line: that Sindri isn't answering, that its views are stalled or rebuilding, or the refusal's own reason and code; empty otherwise.</summary>
    public string ReadProblemText { get; private set => Set(ref field, value); } = string.Empty;

    // The list read of the last round failed: the card says no all-clear beside it.
    private bool ListFailed => ReadProblem != LinearReadProblem.None;

    // The last read failed. A bare 404 is an older Sindri that needs a restart; nothing answering is "isn't answering"; a refusal with one of Sindri's
    // codes comes from a Sindri that answers, and says its own reason (#5259).
    private void Unanswered(Error error)
    {
        var problem = Classify(error);
        if (problem == LinearReadProblem.Older)
        {
            ReadProblem = problem;
            SindriOlder();
        }
        else
        {
            ReadFailed(problem, error);
        }

        Notify();   // the card's all-clear goes while the list read beside it failed
    }

    private static LinearReadProblem Classify(Error error) =>
        OlderSindri.IsNotServed(error) ? LinearReadProblem.Older
        : SindriApiReads.IsNotAnswering(error) ? LinearReadProblem.Unreachable
        : string.Equals(error.Code, ViewsStalledCode, StringComparison.Ordinal) ? LinearReadProblem.ViewsStalled
        : string.Equals(error.Code, ViewsRebuildingCode, StringComparison.Ordinal) || SindriApiReads.IsViewsBehind(error) ? LinearReadProblem.ViewsRebuilding
        : LinearReadProblem.Refused;

    private const string ViewsStalledCode = "SND-VIEW-001";
    private const string ViewsRebuildingCode = "SND-API-010";

    // The running Sindri is reachable but has no Linear routes: one line for the page, never "isn't answering".
    private void SindriOlder()
    {
        IsLoading = false;
        (IsSindriOlder, IsSindriDown, AsOfText) = (true, false, string.Empty);
        (ShowsReadProblem, ReadProblemText) = (false, string.Empty);
        OnChanged(nameof(IsLoading));
        OnChanged(nameof(OlderText));
    }

    // The last read failed: the rows and the filters stay, marked with the time of the last good read. With no good read yet, a line stands where the rows go.
    private void ReadFailed(LinearReadProblem problem, Error error)
    {
        IsLoading = false;
        ReadProblem = problem;
        (IsSindriDown, IsSindriOlder) = (problem == LinearReadProblem.Unreachable, false);
        OnChanged(nameof(OlderText));
        ReadProblemText = problem switch
        {
            LinearReadProblem.Unreachable => Labels.LinearSindriDown,
            LinearReadProblem.ViewsStalled => Labels.LinearViewsStalled(error.Code),
            LinearReadProblem.ViewsRebuilding => Labels.LinearViewsRebuilding(error.Code),
            LinearReadProblem.Refused or LinearReadProblem.None or LinearReadProblem.Older => Labels.LinearReadRefused(Labels.InstanceRefused(error)),
            _ => Labels.LinearReadRefused(Labels.InstanceRefused(error)),
        };
        ShowsReadProblem = true;
        AsOfText = _list is not null && _lastGood is { } at ? Labels.LinearAsOf(Clock(at)) : string.Empty;
        if (_list is null)
        {
            Mine.Show([], total: 0, Labels.LinearListUnread);
        }

        OnChanged(nameof(IsLoading));
    }
}
