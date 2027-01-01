using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <content>Hide, remove and make a board. Only the removal asks for the owner: a hidden project comes back with one tap.</content>
internal sealed partial class PhoneProjectSheetViewModel
{
    private const string Conflict = "SND-PROJECT-409";
    private const int BoardNameMax = 80;

    public bool IsHidden { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether it is the owner's in Linear: such a project can be hidden, and not removed.</summary>
    public bool CanHide => string.Equals(_card.Origin, "led", StringComparison.Ordinal);

    public bool CanRemove => !CanHide;

    public string HideLabel => IsHidden ? "Show on the page again" : "Hide from the page";

    public bool CanCreateBoard => !IsHidden && !string.Equals(_card.Origin, "handMade", StringComparison.Ordinal);

    /// <summary>Gets what the last tap did, or null.</summary>
    public string? Said { get; private set => Set(ref field, value); }

    /// <summary>Gets why the last tap did nothing, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether a write is under way: no other starts meanwhile.</summary>
    public bool IsBusy
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsReady));
        }
    }

    public bool IsReady => !IsBusy;

    public bool IsAskingRemove { get; private set => Set(ref field, value); }

    /// <summary>Gets what the removal asks, by the name of the phone's own check.</summary>
    public string RemoveHint => _context.BiometricGate.Guidance ?? (_context.BiometricGate.Label + ". Linear and GitHub keep everything.");

    public PhoneCommand Hide { get; }

    public PhoneCommand AskRemove { get; }

    public PhoneCommand KeepProject { get; }

    public PhoneCommand Remove { get; }

    public PhoneCommand CreateBoard { get; }

    private Task ChangeHidden() => Write(async () =>
    {
        var hide = !IsHidden;
        var done = await _context.Api.HideProject(_context.Address(), new ProjectHide(Id, hide, _card.Version), CancellationToken.None).ConfigureAwait(true);
        await Told(done, hide ? "Hidden. It is under Hidden in All." : "It is on your page again.").ConfigureAwait(true);
    });

    private Task Detach() => Write(async () =>
    {
        // why: what the person was shown is what is removed, also when a read comes in while the phone asks
        var (id, version, title) = (Id, _card.Version, Title);
        var target = new WriteTarget(id, ShortSha: null, $"Remove {title} from your page");
        if (await _context.BiometricGate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
        {
            Problem = ProjectWords.NotConfirmed(_context.BiometricGate);
            return;
        }

        var done = await _context.Api.DetachProject(_context.Address(), id, new ProjectDetach(version), CancellationToken.None).ConfigureAwait(true);
        IsAskingRemove = false;
        await Told(done, $"{title} removed.").ConfigureAwait(true);
    });

    private Task MakeBoard() => Write(async () =>
    {
        var name = Title.Length > BoardNameMax ? Title[..BoardNameMax].TrimEnd() : Title;
        var made = await _context.Api.CreateBoard(_context.Address(), new CreateBoardBody(name, ProjectKey: Id), CancellationToken.None).ConfigureAwait(true);
        if (made.IsError)
        {
            Problem = "No board was made. " + ProjectWords.Failed(_context, made.Error, "boards from a project");
        }
        else if (made.Value.Board?.Id is { } board)
        {
            _context.OpenBoard(board);
        }
        else
        {
            Said = Labels.ProjectBoardCreated(name) + ". It is in Boards.";
        }
    });

    private async Task Told(Result<ProjectAcceptedView> answer, string done)
    {
        if (!answer.IsError)
        {
            await _read(done).ConfigureAwait(true);
        }
        else if (string.Equals(answer.Error.Code, Conflict, StringComparison.Ordinal))
        {
            Problem = "This project changed on the computer. It is read again now: look at it, then tap again.";
            await _read(null).ConfigureAwait(true);
        }
        else
        {
            Problem = ProjectWords.Failed(_context, answer.Error);
        }
    }

    private async Task Write(Func<Task> write)
    {
        if (IsBusy)
        {
            return;
        }

        (Said, Problem, IsBusy) = (null, null, true);
        try
        {
            await write().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
