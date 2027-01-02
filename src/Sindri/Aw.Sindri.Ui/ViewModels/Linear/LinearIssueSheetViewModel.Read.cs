using Aw.Kernel;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The sheet's read and what it draws (<see cref="LinearIssueSheetViewModel"/>, continued).</summary>
internal sealed partial class LinearIssueSheetViewModel
{
    private const string NotSyncedCode = "SND-LINEAR-005";

    private async Task RunRetryRead(CancellationToken cancellationToken)
    {
        if (!IsShown)
        {
            Clear();
            Phase = FramePhase.Loading;
        }

        var retry = ++_retryGeneration;
        IsRetryingRead = true;
        try
        {
            await Read(fromRetry: true, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (retry == _retryGeneration)
            {
                IsRetryingRead = false;
            }
        }
    }

    private Task Read(CancellationToken cancellationToken) => Read(fromRetry: false, cancellationToken);

    private async Task Read(bool fromRetry, CancellationToken cancellationToken)
    {
        if (CurrentUrl() is not { } url || Key.Length == 0)
        {
            return;
        }

        _url = url;
        var generation = ++_generation;
        var answer = await Api.LinearIssue(url, Key, cancellationToken).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;   // a newer read, or another issue, took over
        }

        if (answer.IsSuccess)
        {
            DrawUnlessEditing(answer.Value);

            if (fromRetry)
            {
                FocusAfterRetry(succeeded: true);
            }

            await LoadLookups(answer.Value, cancellationToken).ConfigureAwait(true);
        }
        else
        {
            Failed(answer.Error);
            if (fromRetry)
            {
                FocusAfterRetry(succeeded: false);
            }
        }
    }

    // The owner's edits, a save out or a 409 on screen stay as they are: a refresh must not replace what they are typing.
    private void DrawUnlessEditing(LinearIssueOne issue)
    {
        if (!KeepEdits())
        {
            Draw(issue, keepEdits: false);
        }
        else
        {
            SetCanRetryRead(canRetry: false);
            Note = string.Empty;
        }
    }

    private void FocusAfterRetry(bool succeeded)
    {
        if (succeeded)
        {
            FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.Sheet));
        }
        else if (CanRetryRead || CanRetryNote)
        {
            FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.ReadRetry));
        }
    }

    private void Draw(LinearIssueOne issue, bool keepEdits)
    {
        // The title and the field values are Linear's text: drawn plain (the edit boxes keep the text as Linear holds it).
        Title = UntrustedText.Line(issue.Title);
        Fields =
        [
            Field("state", issue.State.Name),
            Field("priority", Labels.LinearPriority(issue.Priority)),
            Field("assignee", issue.Assignee?.Name ?? Labels.LinearUnassigned),
            Field("cycle", issue.Cycle?.Name),
            Field("labels", issue.Labels.Count > 0 ? string.Join(", ", issue.Labels.Select(l => UntrustedText.Line(l.Name))) : null),
            Field("project", issue.Project?.Name),
        ];
        (PrText, _pr) = issue.Pr is { } pr ? (Labels.LinearPrChip(pr.Number, pr.Review), GitHubPr(pr.Url)) : (string.Empty, null);
        CanOpenPr = _pr is not null;
        Description = string.IsNullOrWhiteSpace(issue.Description) ? [] : LinearText.Lines(issue.Description, Open);
        _comments = issue.Comments;
        DrawComments(issue.Team.Key);
        RemovedNote = issue.Removed ? Labels.LinearIssueRemoved(issue.Key) : string.Empty;
        SetCanRetryRead(canRetry: false);
        (ProblemText, Note) = (string.Empty, string.Empty);
        DrawEdit(issue, keepEdits);
        Phase = FramePhase.Shown;
    }

    private static LinearIssueFieldViewModel Field(string field, string? value) => new(Labels.LinearIssueField(field), value is null ? Labels.LinearFieldNone : UntrustedText.Line(value));

    // https://github.com/owner/repo/pull/N is a PR the Reviews tab can open; any other address is shown as text.
    private static (string Repo, int Number)? GitHubPr(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is [var owner, var repo, "pull", var number]
        && int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0
            ? (owner + "/" + repo, n)
            : null;

    private Task<bool> Open(Uri uri, CancellationToken cancellationToken) => LinkLaunch.Open(uri, cancellationToken);

    private void Failed(Error error)
    {
        var notSynced = string.Equals(error.Code, NotSyncedCode, StringComparison.Ordinal);
        var retryable = !notSynced && !OlderSindri.IsNotServed(error);
        if (KeepShown(notSynced))
        {
            // The fields stay: they are the last read's. A not-synced answer only says Sindri lost the issue; typed edits, a typed comment or a write out are not thrown away for it.
            SetCanRetryRead(retryable);
            Note = notSynced ? string.Empty : Unanswered(error);
            return;
        }

        Clear();
        _linearAddress = notSynced ? LinearAddress(error) : null;
        SetCanRetryRead(retryable);
        ProblemText = notSynced ? Labels.LinearIssueNotSynced(Key) : Unanswered(error);
        Phase = ProblemPhase(notSynced, error);
        OnChanged(nameof(CanOpenInLinear));
    }

    private bool KeepShown(bool notSynced) => IsShown && (!notSynced || HasUnsaved || IsLocked || IsCommentLocked);

    private bool KeepEdits() => IsShown && (HasChanges || IsLocked || HasConflict);

    private static FramePhase ProblemPhase(bool notSynced, Error error) =>
        notSynced ? FramePhase.NotFound
        : IsUnreadableBody(error) ? FramePhase.Unreadable
        : FramePhase.Refused;

    // An older running Sindri has no issue route (a bare 404): it needs a restart. "Sindri isn't answering" is only for nothing answering (SND-UI-001, SND-UI-002); any other refusal keeps its own reason and code (#5305).
    private static string Unanswered(Error error) =>
        OlderSindri.IsNotServed(error) ? Labels.LinearSindriOlder
        : SindriApiReads.IsNotAnswering(error) ? Labels.LinearSindriDown
        : Labels.InstanceRefused(error);

    // 200 with a body this build can't parse (SindriUiErrors.BadAnswer, ErrorKind.Invalid); a bare 404 or 500 is BadStatus (ErrorKind.Unavailable) and stays Refused.
    private static bool IsUnreadableBody(Error error) =>
        string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal) && error.Kind == ErrorKind.Invalid;

    private void SetCanRetryRead(bool canRetry)
    {
        if (_canRetryRead == canRetry)
        {
            return;
        }

        _canRetryRead = canRetry;
        OnChanged(nameof(CanRetryRead));
        OnChanged(nameof(CanRetryNote));
    }

    private void Clear()
    {
        _retryGeneration++;
        IsRetryingRead = false;
        SetCanRetryRead(canRetry: false);
        (Title, ProblemText, Note, RemovedNote, PrText) = (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        (Fields, Description, Comments, _comments, _pr, CanOpenPr) = ([], [], [], [], null, false);
        Threads.Clear();
        _linearAddress = null;
        ResetBoardChoices();
        ClearEdit();
    }

    // The 404's url (Ph3 reads contract (e)): https on linear.app or a subdomain of it, judged by the punycode host so a
    // lookalike can't pass, and no user name; anything else, or none, offers no button.
    private static Uri? LinearAddress(Error error) =>
        error.Extensions?.FirstOrDefault(m => string.Equals(m.Key, "url", StringComparison.Ordinal)).Value is { ValueKind: System.Text.Json.JsonValueKind.String } url
        && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri)
        && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && uri.UserInfo.Length == 0
        && (string.Equals(uri.IdnHost, "linear.app", StringComparison.OrdinalIgnoreCase) || uri.IdnHost.EndsWith(".linear.app", StringComparison.OrdinalIgnoreCase))
            ? uri
            : null;
}
