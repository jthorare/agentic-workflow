using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>The sheet that puts a project on the page: one from Linear, or one made by hand. Both ask for the owner.</summary>
internal sealed class PhoneProjectAddViewModel : ObservableObject
{
    private readonly PhoneTabContext _context;
    private readonly Func<string, string, Task> _added;
    private readonly PhoneCommand _fromLinear;
    private readonly PhoneCommand _byHand;
    private IReadOnlyList<PhoneLinearChoice> _all = [];
    private bool _wasRead;

    /// <summary>The sheet.</summary>
    /// <param name="context">The computer.</param>
    /// <param name="added">Told the id and the name of the project that was put on the page.</param>
    internal PhoneProjectAddViewModel(PhoneTabContext context, Func<string, string, Task> added)
    {
        (_context, _added) = (context, added);
        (_fromLinear, _byHand) = (new PhoneCommand(() => IsByHand = false), new PhoneCommand(() => IsByHand = true));
        Load = new PhoneCommand(Read);
        AddByHand = new PhoneCommand(MakeByHand);
        KeepEditing = new PhoneCommand(() => IsAskingDiscard = false);
    }

    public IReadOnlyList<PhoneChoice> Ways => [new(Labels.ProjectAddFromLinear, !IsByHand, _fromLinear), new(Labels.ProjectAddByHand, IsByHand, _byHand)];

    public bool IsByHand
    {
        get;
        private set
        {
            Set(ref field, value);
            Problem = null;
            OnChanged(nameof(Ways));
        }
    }

    public string Search
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            ShowChoices();
        }
    } = string.Empty;

    public IReadOnlyList<PhoneLinearChoice> Choices { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets what stands in place of the Linear projects, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>Gets why the Linear projects can't be read, or null.</summary>
    public string? ReadProblem { get; private set => Set(ref field, value); }

    /// <summary>Gets why the project was not added, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    public string Name
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanAdd));
        }
    } = string.Empty;

    public string Target { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    public string Notes { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    public bool IsBusy
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsReady));
            OnChanged(nameof(CanAdd));
            OnChanged(nameof(AddLabel));
        }
    }

    public bool IsReady => !IsBusy;

    public bool CanAdd => !IsBusy && !string.IsNullOrWhiteSpace(Name);

    public string AddLabel => IsBusy ? "Adding…" : Labels.ProjectAddHeading;

    public string OwnerHint => _context.BiometricGate.Guidance ?? _context.BiometricGate.Label;

    public bool IsAskingDiscard { get; private set => Set(ref field, value); }

    public PhoneCommand Load { get; }

    public PhoneCommand AddByHand { get; }

    public PhoneCommand KeepEditing { get; }

    private bool IsDirty => Name.Length + Target.Length + Notes.Length > 0;

    /// <summary>Says whether the sheet may close now. With words typed in it, it asks first.</summary>
    /// <returns>Whether it may.</returns>
    internal bool MayClose()
    {
        if (IsBusy)
        {
            return false;
        }

        if (!IsDirty)
        {
            return true;
        }

        (IsByHand, IsAskingDiscard) = (true, true);
        return false;
    }

    private async Task Read()
    {
        (ReadProblem, Status) = (null, _wasRead ? Status : Labels.ProjectAddLinearLoading);
        var read = await _context.Api.LinearProjects(_context.Address(), CancellationToken.None).ConfigureAwait(true);
        if (read.IsError || read.Value.Error is { Length: > 0 })
        {
            Status = null;
            ReadProblem = read.IsError ? ProjectWords.Failed(_context, read.Error) : UntrustedText.Block(read.Value.Error ?? string.Empty);
            return;
        }

        _wasRead = true;
        _all = [.. read.Value.Projects.Select(Choice)];
        ShowChoices();
    }

    private PhoneLinearChoice Choice(ProjectLinearChoice served)
    {
        var name = UntrustedText.Line(served.Name);
        var lead = served.Lead is null ? null : UntrustedText.Line(served.Lead);
        var attach = new PhoneCommand(() => Send(served.Key, name, new ProjectAttach(Linear: served.Key)));
        return new(name, Labels.ProjectLinearDetail(lead, served.State, served.OpenIssues), attach);
    }

    private void ShowChoices()
    {
        if (!_wasRead)
        {
            return;
        }

        var search = Search.Trim();
        Choices = search.Length == 0 ? _all : [.. _all.Where(c => c.Name.Contains(search, StringComparison.OrdinalIgnoreCase))];
        Status = Choices.Count > 0 ? null : _all.Count == 0 ? Labels.ProjectAddLinearEmpty : Labels.ProjectAddLinearNoMatch;
    }

    private Task MakeByHand()
    {
        var (name, target, notes) = (Name.Trim(), Target.Trim(), Notes.Trim());
        if (name.Length == 0)
        {
            return Task.CompletedTask;
        }

        if (target.Length > 0 && ProjectRows.TargetDay(target) is null)
        {
            Problem = Labels.ProjectAddBadTarget;
            return Task.CompletedTask;
        }

        return Send("new project", name, new ProjectAttach(Name: name, Target: target.Length == 0 ? null : target, Notes: notes.Length == 0 ? null : notes));
    }

    private async Task Send(string id, string name, ProjectAttach attach)
    {
        if (IsBusy)
        {
            return;
        }

        (Problem, IsAskingDiscard, IsBusy) = (null, false, true);
        string? project;
        try
        {
            project = await Attach(id, name, attach).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        if (project is not null)
        {
            (Name, Target, Notes) = (string.Empty, string.Empty, string.Empty);
            await _added(project, name).ConfigureAwait(true);
        }
    }

    private async Task<string?> Attach(string id, string name, ProjectAttach attach)
    {
        var target = new WriteTarget(id, ShortSha: null, $"Add {name} to your page");
        if (await _context.BiometricGate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
        {
            Problem = ProjectWords.NotConfirmed(_context.BiometricGate);
            return null;
        }

        var done = await _context.Api.AttachProject(_context.Address(), attach, CancellationToken.None).ConfigureAwait(true);
        if (done.IsError)
        {
            Problem = "Not added. " + ProjectWords.Failed(_context, done.Error);
            return null;
        }

        return done.Value.Project;
    }
}
