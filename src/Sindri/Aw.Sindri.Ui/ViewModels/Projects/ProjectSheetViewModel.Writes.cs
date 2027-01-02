using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's writes (<see cref="ProjectSheetViewModel"/>, continued): each sends the version the sheet read.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>Saves the form's fields.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task Save(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !IsEditing || !CanSave)
        {
            return;
        }

        var card = one.Project;
        var (branches, items) = (ProjectSourceText.Branches(EditBranches), ProjectSourceText.Items(EditItems));
        (BranchesInvalid, ItemsInvalid) = (branches.Problem is not null, items.Problem is not null);
        if (BranchesInvalid || ItemsInvalid)
        {
            SaveError = string.Join('\n', new[] { branches.Problem, items.Problem }.OfType<string>());   // each red box says why, one line each
            return;
        }

        var change = EditedChange(card, branches.Value, items.Value);
        if (IsEmpty(change))
        {
            IsEditing = false;   // nothing was edited
            return;
        }

        SourcesNote = string.Empty;
        if (await Send((url, ct) => Api.ChangeProject(url, card.Id, change, ct), cancellationToken).ConfigureAwait(true) is { } accepted)
        {
            await FinishSave(card.Id, accepted, cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task FinishSave(string projectId, ProjectAcceptedView accepted, CancellationToken cancellationToken)
    {
        if (!string.Equals(Id, projectId, StringComparison.Ordinal))
        {
            return;
        }

        await Saved(cancellationToken).ConfigureAwait(true);
        if (accepted.BranchesFromLinks is { Count: > 0 } moved && IsShown && string.Equals(Id, projectId, StringComparison.Ordinal))
        {
            SourcesNote = string.Join('\n', moved.Select(static m => Labels.ProjectBranchFromLink(UntrustedText.Line(m.Branch), UntrustedText.Line(m.Link))));
        }
    }

    // The form's fields with its typed sources: a list goes along only when it differs from the card's.
    private ProjectChange EditedChange(ProjectCardView card, IReadOnlyList<ProjectBranchView> branches, IReadOnlyList<string> items) =>
        EditedChange(card) with { Branches = ChangedBranches(card, branches), Items = ChangedItems(card, items) };

    // The form's fields as a change: only what differs from the card read, an emptied target or notes as a clear. A led card sends its notes only: its name, links and target are Linear's (#4509).
    private ProjectChange EditedChange(ProjectCardView card)
    {
        var (notes, was) = (EditNotes.Trim(), card.Notes?.Trim());
        var change = new ProjectChange(card.Version, Notes: NewText(notes, was), ClearNotes: notes.Length == 0 && !string.IsNullOrEmpty(was));
        if (!CanEdit)
        {
            return change;
        }

        var target = TargetIso();
        var links = EditLinks.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return change with
        {
            Name = EditedName(card),
            Links = links.SequenceEqual(OwnerLinks(card), StringComparer.Ordinal) ? null : links,
            Target = NewText(target, card.Target),
            ClearTarget = target.Length == 0 && card.Target is not null,
        };
    }

    private static readonly BranchComparer _branchKey = new();

    private sealed class BranchComparer : IEqualityComparer<ProjectBranchView>
    {
        public bool Equals(ProjectBranchView? x, ProjectBranchView? y) =>
            x is not null && y is not null && string.Equals(x.Repo, y.Repo, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Name, y.Name, StringComparison.Ordinal) && x.Prefix == y.Prefix;

        public int GetHashCode(ProjectBranchView obj) => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Repo), obj.Name, obj.Prefix);
    }

    // The typed branches, none twice (the server's key: repo without case, name, prefix), when they differ from the card's (an emptied field is an empty list), else null.
    private static List<ProjectBranchView>? ChangedBranches(ProjectCardView card, IReadOnlyList<ProjectBranchView> typed)
    {
        var once = typed.DistinctBy(static b => b, _branchKey).ToList();
        return once.ToHashSet(_branchKey).SetEquals(card.Branches ?? []) ? null : once;   // a set: the order is not a change
    }

    // The typed items, none twice, when they differ from the card's, else null.
    private static List<string>? ChangedItems(ProjectCardView card, IReadOnlyList<string> typed)
    {
        var once = typed.Distinct(StringComparer.Ordinal).ToList();
        return once.ToHashSet(StringComparer.Ordinal).SetEquals(card.Items ?? []) ? null : once;   // a set like the branches: the order is not a change
    }

    // The edited name when the name can be edited and differs, else null.
    private string? EditedName(ProjectCardView card) =>
        CanEditName && !string.Equals(EditName.Trim(), card.Name, StringComparison.Ordinal) ? EditName.Trim() : null;

    // The edited text when it is not empty and differs from the one read, else null.
    private static string? NewText(string edited, string? was) =>
        edited.Length > 0 && !string.Equals(edited, was, StringComparison.Ordinal) ? edited : null;

    /// <summary>Sets the owner's state to the picked one.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task SetState(CancellationToken cancellationToken)
    {
        if (_one is not { } one || SelectedState is not { } state)
        {
            return;
        }

        var change = new ProjectChange(one.Project.Version, State: state.Value);
        if (await Send((url, ct) => Api.ChangeProject(url, one.Project.Id, change, ct), cancellationToken).ConfigureAwait(true) is not null)
        {
            await Saved(cancellationToken, closeForm: false).ConfigureAwait(true);
        }
        else
        {
            SelectedState = StateChoices.FirstOrDefault(s => string.Equals(s.Value, one.Project.State, StringComparison.Ordinal));   // a refused pick leaves no mark
        }
    }

    /// <summary>A state chip was picked: the state is saved at once (#3719).</summary>
    /// <param name="choice">The chip.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal Task PickState(ProjectStateChoice choice, CancellationToken cancellationToken)
    {
        if (IsSaving)
        {
            return Task.CompletedTask;   // the chip is disabled while a write is in flight; a pick that gets here is dropped unmarked
        }

        SelectedState = choice;
        return SetState(cancellationToken);
    }

    /// <summary>Gives the state back to Linear's.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task ClearState(CancellationToken cancellationToken)
    {
        if (_one is not { } one)
        {
            return;
        }

        var change = new ProjectChange(one.Project.Version, ClearState: true);
        if (await Send((url, ct) => Api.ChangeProject(url, one.Project.Id, change, ct), cancellationToken).ConfigureAwait(true) is not null)
        {
            await Saved(cancellationToken, closeForm: false).ConfigureAwait(true);
        }
    }

    /// <summary>Removes the attachment.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task Remove(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanRemove)
        {
            return;
        }

        var detach = new ProjectDetach(one.Project.Version);
        if (await Send((url, ct) => Api.DetachProject(url, one.Project.Id, detach, ct), cancellationToken).ConfigureAwait(true) is not null)
        {
            IsConfirmingRemove = false;
            Finish(ProjectDone.Removed, Labels.ProjectRemoved(Heading), wentToFinished: false);
        }
    }

    /// <summary>Hides the led project.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task Hide(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanHide || IsEditing)
        {
            return;
        }

        var hide = new ProjectHide(one.Project.Id, Hidden: true, one.Project.Version);
        if (await Send((url, ct) => Api.HideProject(url, hide, ct), cancellationToken).ConfigureAwait(true) is not null)
        {
            Finish(ProjectDone.Hidden, Labels.ProjectHidden(Heading), wentToFinished: false);
        }
    }

    /// <summary>Brings a hidden project back.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task Unhide(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanUnhide)
        {
            return;
        }

        var hide = new ProjectHide(one.Project.Id, Hidden: false, one.Project.Version);
        if (await Send((url, ct) => Api.HideProject(url, hide, ct), cancellationToken).ConfigureAwait(true) is not null)
        {
            Finish(ProjectDone.Unhidden, Labels.ProjectUnhidden(Heading), IsFinished(one.Project.State));
        }
    }

    // Sends one write; returns the accepted answer on success, else null. A refusal stays under the button with the fields kept, a stale version says so and offers Reload.
    private async Task<ProjectAcceptedView?> Send(Func<Uri, CancellationToken, Task<Result<ProjectAcceptedView>>> call, CancellationToken cancellationToken)
    {
        if (IsSaving || _url is not { } url)
        {
            return null;
        }

        (SaveError, IsConflict, IsSaving) = (string.Empty, false, true);
        Result<ProjectAcceptedView> answer;
        try
        {
            answer = await call(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsSaving = false;
        }

        if (answer.IsSuccess)
        {
            return answer.Value;
        }

        MarkRefusedField(answer.Error);
        IsConflict = string.Equals(answer.Error.Code, Conflict, StringComparison.Ordinal);
        SaveError = IsConflict ? Labels.ProjectChangedElsewhere : Labels.ProjectWriteFailed(answer.Error);
        return null;
    }

    // SND-PROJECT-004 names its field in the "field" member or at the start of its message ("branches: ..."): the box of a typed list gets the outline the client check gives it.
    private void MarkRefusedField(Error error)
    {
        if (!string.Equals(error.Code, "SND-PROJECT-004", StringComparison.Ordinal))
        {
            return;
        }

        var field = error.Extensions?.Where(m => string.Equals(m.Key, "field", StringComparison.Ordinal) && m.Value.ValueKind == JsonValueKind.String).Select(m => m.Value.GetString()).FirstOrDefault()
            ?? error.Message.Split(':')[0];
        (BranchesInvalid, ItemsInvalid) = (string.Equals(field, "branches", StringComparison.Ordinal), string.Equals(field, "items", StringComparison.Ordinal));
    }

    // A state write leaves an open edit form and its typed fields alone; the form's own Save closes it.
    private async Task Saved(CancellationToken cancellationToken, bool closeForm = true)
    {
        if (closeForm)
        {
            IsEditing = false;
        }

        Announcement = Labels.ProjectSaved(Heading);
        await Read(cancellationToken).ConfigureAwait(true);
    }

    private void Finish(ProjectDone kind, string said, bool wentToFinished)
    {
        Announcement = said;
        Done?.Invoke(this, new ProjectDoneEventArgs(kind, Id, said, wentToFinished));
    }

    private static bool IsFinished(string? state) =>
        string.Equals(state, "done", StringComparison.Ordinal) || string.Equals(state, "canceled", StringComparison.Ordinal);

    private const string Conflict = "SND-PROJECT-409";
}
