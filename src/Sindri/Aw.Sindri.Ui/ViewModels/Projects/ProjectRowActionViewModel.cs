using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The inline state picker (S) and hide/unhide confirm (H) on a selected row of the Projects page (#2962, amended for #2978).</summary>
internal sealed class ProjectRowActionViewModel(
    ISindriApi api,
    Func<Uri?> apiUrl,
    Func<string, string, CancellationToken, Task> onStateSaved,
    Func<ProjectDoneEventArgs, CancellationToken, Task> onDone) : ObservableObject
{
    private const string Conflict = "SND-PROJECT-409";
    private string _id = string.Empty;
    private string _name = string.Empty;
    private long _version;
    private bool _hiding;
    private bool _finished;
    private string? _openedState;
    private int _generation;

    internal event EventHandler<ValueEventArgs<string>>? Closed;
    internal event EventHandler<ValueEventArgs<string>>? SelectionAnnounced;

    public bool IsOpen { get; private set => Set(ref field, value); }
    public bool IsStatePicker { get; private set => Set(ref field, value); }
    public bool IsLinearOwnedState { get; private set => Set(ref field, value); }
    public bool IsConfirmingHide => IsOpen && !IsStatePicker;
    public bool CanPickState => IsStatePicker && !IsLinearOwnedState;
    public bool ShowsNoMatches => CanPickState && Choices.Count == 0;
    public string NoMatchesText { get; } = Labels.NoMatches;
    public string Heading { get; private set => Set(ref field, value); } = string.Empty;
    public string Message { get; private set => Set(ref field, value); } = string.Empty;
    public string ConfirmText => _hiding ? Labels.ProjectHide : Labels.ProjectUnhide;
    public string CancelText { get; } = Labels.ProjectCancelEdit;
    public string FilterText { get; private set => Set(ref field, value); } = string.Empty;
    public string Error { get; private set => Set(ref field, value); } = string.Empty;
    public bool IsSaving { get; private set => Set(ref field, value); }
    public IReadOnlyList<ProjectPickerOption> Options { get; } = [.. ProjectStateChoice.All.Select(static c => new ProjectPickerOption(c))];
    public IReadOnlyList<ProjectStateChoice> Choices { get; private set { Set(ref field, value); SyncOptions(); } } = [];
    public ProjectStateChoice? Picked { get; private set { Set(ref field, value); SyncOptions(); } }

    internal void OpenState(ProjectCardView card, bool hidden)
    {
        if (IsSaving) { return; }
        var owned = ProjectCapabilities.IsOwned(card.Origin, hidden);
        Start(card, Labels.ProjectStatePickerHeading(UntrustedText.Line(card.Name)), statePicker: true);
        (IsLinearOwnedState, Message) = (!owned, owned ? string.Empty : hidden ? Labels.ProjectStateHidden : Labels.ProjectStateOwnedByLinear);
        Choices = owned ? ProjectStateChoice.All : [];
        _openedState = card.State;
        Picked = owned ? ProjectStateChoice.All.FirstOrDefault(s => string.Equals(s.Value, card.State, StringComparison.Ordinal)) : null;
        NotifyModes();
    }

    internal bool OpenHideConfirm(ProjectCardView card, bool hidden)
    {
        if (IsSaving || (!ProjectCapabilities.CanUnhide(hidden) && !ProjectCapabilities.CanHide(card.Origin, hidden))) { return false; }
        _hiding = !hidden;
        var name = UntrustedText.Line(card.Name);
        Start(card, hidden ? Labels.ProjectUnhideQuestion(name) : Labels.ProjectHideQuestion(name), statePicker: false);
        NotifyModes();
        return true;
    }

    internal bool HandleKey(string key) =>
        string.Equals(key, "Up", StringComparison.Ordinal) || string.Equals(key, "Left", StringComparison.Ordinal) ? Do(() => Move(-1))
        : string.Equals(key, "Down", StringComparison.Ordinal) || string.Equals(key, "Right", StringComparison.Ordinal) ? Do(() => Move(1))
        : HandleCommandKey(key);

    private bool HandleCommandKey(string key) =>
        string.Equals(key, "Enter", StringComparison.Ordinal) || string.Equals(key, "Return", StringComparison.Ordinal) ? Do(() => _ = Confirm(CancellationToken.None))
        : string.Equals(key, "Escape", StringComparison.Ordinal) ? Do(Close)
        : string.Equals(key, "Back", StringComparison.Ordinal) ? Do(Backspace)
        : string.Equals(key, "Space", StringComparison.Ordinal) ? Do(() => Type(' '))
        : key.Length == 1 && char.IsAsciiLetter(key[0]) && Do(() => Type(char.ToLowerInvariant(key[0])));

    internal void Move(int step)
    {
        if (IsSaving || !CanPickState || Choices.Count == 0) { return; }
        var at = Picked is { } p ? Choices.TakeWhile(c => c != p).Count() : Choices.Count;
        var next = Choices[at < Choices.Count ? Math.Clamp(at + step, 0, Choices.Count - 1) : 0];
        if (next != Picked) { Picked = next; SelectionAnnounced?.Invoke(this, new ValueEventArgs<string>(next.Word)); }
    }

    internal void Pick(ProjectStateChoice choice) { if (!IsSaving && CanPickState) { Picked = choice; } }

    internal void Type(char ch) { if (!IsSaving && CanPickState && !char.IsControl(ch)) { ApplyFilter(FilterText + ch); } }

    internal void Backspace() { if (!IsSaving && CanPickState && FilterText.Length > 0) { ApplyFilter(FilterText[..^1]); } }

    internal Task Confirm(CancellationToken cancellationToken)
    {
        if (!IsOpen || IsSaving) { return Task.CompletedTask; }
        if (IsLinearOwnedState) { Close(); return Task.CompletedTask; }
        return IsStatePicker ? ConfirmState(cancellationToken) : ConfirmHide(cancellationToken);
    }

    internal void Close()
    {
        if (!IsOpen || IsSaving) { return; }
        var id = _id;
        _generation++;
        Reset();
        Closed?.Invoke(this, new ValueEventArgs<string>(id));
    }

    internal void CancelSilent()
    {
        if (!IsOpen) { return; }
        _generation++;
        Reset();
    }

    private Task ConfirmState(CancellationToken ct)
    {
        if (Picked is not { } choice) { return Task.CompletedTask; }
        if (string.Equals(choice.Value, _openedState, StringComparison.Ordinal)) { Close(); return Task.CompletedTask; }
        var (id, name, version) = (_id, _name, _version);
        return Send((url, t) => api.ChangeProject(url, id, new ProjectChange(version, State: choice.Value), t), t => onStateSaved(id, Labels.ProjectSaved(name), t), ct);
    }

    private Task ConfirmHide(CancellationToken ct)
    {
        var (id, name, version, hiding, finished) = (_id, _name, _version, _hiding, _finished);
        var done = new ProjectDoneEventArgs(hiding ? ProjectDone.Hidden : ProjectDone.Unhidden, id, hiding ? Labels.ProjectHidden(name) : Labels.ProjectUnhidden(name), finished);
        return Send((url, t) => api.HideProject(url, new ProjectHide(id, Hidden: hiding, version), t), t => onDone(done, t), ct);
    }

    private void Start(ProjectCardView card, string heading, bool statePicker)
    {
        _generation++;
        (_id, _name, _version, _finished) = (card.Id, UntrustedText.Line(card.Name), card.Version, ProjectCapabilities.IsFinished(card.State));
        (Heading, Message, FilterText, Error, IsStatePicker, IsLinearOwnedState, Choices, Picked, IsOpen) = (heading, string.Empty, string.Empty, string.Empty, statePicker, false, [], null, true);
    }

    private async Task Send(Func<Uri, CancellationToken, Task<Result<ProjectAcceptedView>>> call, Func<CancellationToken, Task> after, CancellationToken cancellationToken)
    {
        if (apiUrl() is not { } url) { return; }
        var (id, gen) = (_id, _generation);
        (Error, IsSaving) = (string.Empty, true);
        try
        {
            var answer = await call(url, cancellationToken).ConfigureAwait(true);
            if (answer.IsError) { await HandleError(url, id, gen, answer.Error, cancellationToken).ConfigureAwait(true); return; }
        }
        finally
        {
            IsSaving = false;
        }

        if (gen == _generation)
        {
            Reset();
            await after(cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task HandleError(Uri url, string id, int gen, Error error, CancellationToken cancellationToken)
    {
        if (gen != _generation) { return; }
        if (!string.Equals(error.Code, Conflict, StringComparison.Ordinal)) { Error = Labels.ProjectWriteFailed(error); return; }
        Error = Labels.ProjectChangedElsewhere;
        var fresh = await api.Project(url, id, cancellationToken).ConfigureAwait(true);
        if (fresh.IsSuccess && gen == _generation) { (_version, _openedState) = (fresh.Value.Project.Version, fresh.Value.Project.State); }
    }

    private void ApplyFilter(string filter)
    {
        FilterText = filter;
        var q = filter.Trim();
        Choices = q.Length == 0 ? ProjectStateChoice.All : [.. ProjectStateChoice.All.Where(c => c.Word.Contains(q, StringComparison.OrdinalIgnoreCase))];
        Picked = Picked is not null && Choices.Contains(Picked) ? Picked : Choices.Count > 0 ? Choices[0] : null;
        SelectionAnnounced?.Invoke(this, new ValueEventArgs<string>(Picked?.Word ?? Labels.NoMatches));
    }

    private void SyncOptions()
    {
        foreach (var option in Options)
        {
            option.IsShown = CanPickState && Choices.Contains(option.Choice);
            option.IsPicked = option.IsShown && option.Choice == Picked;
        }

        OnChanged(nameof(ShowsNoMatches));
    }

    private void Reset()
    {
        (IsOpen, IsStatePicker, IsLinearOwnedState, Heading, Message, FilterText, Error, Choices, Picked) = (false, false, false, string.Empty, string.Empty, string.Empty, string.Empty, [], null);
        NotifyModes();
    }

    private void NotifyModes() { OnChanged(nameof(CanPickState)); OnChanged(nameof(IsConfirmingHide)); OnChanged(nameof(ConfirmText)); SyncOptions(); }
    private static bool Do(Action run) { run(); return true; }
}
