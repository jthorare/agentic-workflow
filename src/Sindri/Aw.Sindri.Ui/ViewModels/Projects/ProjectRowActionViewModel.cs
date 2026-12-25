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
    private string _id = string.Empty;
    private string _name = string.Empty;
    private long _version;
    private bool _hiding;
    private bool _finished;

    internal event EventHandler<ValueEventArgs<string>>? Closed;

    public bool IsOpen { get; private set => Set(ref field, value); }
    public bool IsStatePicker { get; private set => Set(ref field, value); }
    public bool IsLinearOwnedState { get; private set => Set(ref field, value); }
    public bool IsConfirmingHide => IsOpen && !IsStatePicker;
    public bool CanPickState => IsStatePicker && !IsLinearOwnedState;
    public string Heading { get; private set => Set(ref field, value); } = string.Empty;
    public string Message { get; private set => Set(ref field, value); } = string.Empty;
    public string ConfirmText => _hiding ? Labels.ProjectHide : Labels.ProjectUnhide;
    public string CancelText { get; } = Labels.ProjectCancelEdit;
    public string FilterText { get; private set => Set(ref field, value); } = string.Empty;
    public string Error { get; private set => Set(ref field, value); } = string.Empty;
    public bool IsSaving { get; private set => Set(ref field, value); }
    public IReadOnlyList<ProjectStateChoice> Choices { get; private set { Set(ref field, value); OnChanged(nameof(ChoiceChips)); } } = [];
    public ProjectStateChoice? Picked { get; private set { Set(ref field, value); OnChanged(nameof(ChoiceChips)); } }
    public IReadOnlyList<ProjectStateChip> ChoiceChips => [.. Choices.Select(c => new ProjectStateChip(c, c == Picked))];

    internal void OpenState(ProjectCardView card, bool hidden)
    {
        var owned = !hidden && !string.Equals(card.Origin, "led", StringComparison.Ordinal);
        Start(card, Labels.ProjectStatePickerHeading(UntrustedText.Line(card.Name)), statePicker: true);
        (IsLinearOwnedState, Message) = (!owned, owned ? string.Empty : hidden ? Labels.ProjectStateHidden : Labels.ProjectStateOwnedByLinear);
        Choices = owned ? ProjectStateChoice.All : [];
        Picked = owned ? ProjectStateChoice.All.FirstOrDefault(s => string.Equals(s.Value, card.State, StringComparison.Ordinal)) ?? ProjectStateChoice.All[0] : null;
        NotifyModes();
    }

    internal bool OpenHideConfirm(ProjectCardView card, bool hidden)
    {
        if (!hidden && !string.Equals(card.Origin, "led", StringComparison.Ordinal))
        {
            return false;
        }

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
        string.Equals(key, "Enter", StringComparison.Ordinal) ? Do(() => _ = Confirm(CancellationToken.None))
        : string.Equals(key, "Escape", StringComparison.Ordinal) ? Do(Close)
        : string.Equals(key, "Back", StringComparison.Ordinal) ? Do(Backspace)
        : key.Length == 1 && char.IsAsciiLetter(key[0]) && Do(() => Type(char.ToLowerInvariant(key[0])));

    internal void Move(int step)
    {
        if (CanPickState && Choices.Count > 0)
        {
            var at = Picked is { } p ? Choices.TakeWhile(c => c != p).Count() : Choices.Count;
            Picked = Choices[at < Choices.Count ? Math.Clamp(at + step, 0, Choices.Count - 1) : 0];
        }
    }

    internal void Pick(ProjectStateChoice choice) => Picked = CanPickState ? choice : Picked;
    internal void Type(char ch) { if (CanPickState && !char.IsControl(ch)) { ApplyFilter(FilterText + ch); } }
    internal void Backspace() { if (CanPickState && FilterText.Length > 0) { ApplyFilter(FilterText[..^1]); } }

    internal Task Confirm(CancellationToken cancellationToken)
    {
        if (!IsOpen || IsSaving)
        {
            return Task.CompletedTask;
        }

        if (IsLinearOwnedState)
        {
            Close();
            return Task.CompletedTask;
        }

        return IsStatePicker ? ConfirmState(cancellationToken) : ConfirmHide(cancellationToken);
    }

    internal void Close()
    {
        if (IsOpen)
        {
            var id = _id;
            Reset();
            Closed?.Invoke(this, new ValueEventArgs<string>(id));
        }
    }

    private Task ConfirmState(CancellationToken ct) => Picked is not { } choice
        ? Task.CompletedTask
        : Send((url, t) => api.ChangeProject(url, _id, new ProjectChange(_version, State: choice.Value), t), t => onStateSaved(_id, Labels.ProjectSaved(_name), t), ct);

    private Task ConfirmHide(CancellationToken ct) =>
        Send((url, t) => api.HideProject(url, new ProjectHide(_id, Hidden: _hiding, _version), t),
            t => onDone(new ProjectDoneEventArgs(_hiding ? ProjectDone.Hidden : ProjectDone.Unhidden, _id, _hiding ? Labels.ProjectHidden(_name) : Labels.ProjectUnhidden(_name), _finished), t), ct);

    private void Start(ProjectCardView card, string heading, bool statePicker)
    {
        (_id, _name, _version, _finished) = (card.Id, UntrustedText.Line(card.Name), card.Version, IsFinished(card.State));
        (Heading, Message, FilterText, Error, IsStatePicker, IsLinearOwnedState, Choices, Picked, IsOpen) = (heading, string.Empty, string.Empty, string.Empty, statePicker, false, [], null, true);
    }

    private async Task Send(Func<Uri, CancellationToken, Task<Result<ProjectAcceptedView>>> call, Func<CancellationToken, Task> after, CancellationToken cancellationToken)
    {
        if (apiUrl() is not { } url)
        {
            return;
        }

        (Error, IsSaving) = (string.Empty, true);
        try
        {
            var answer = await call(url, cancellationToken).ConfigureAwait(true);
            if (answer.IsError) { Error = Labels.ProjectWriteFailed(answer.Error); return; }
            var run = after;
            Reset();
            await run(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void ApplyFilter(string filter)
    {
        FilterText = filter;
        var q = filter.Trim();
        Choices = q.Length == 0 ? ProjectStateChoice.All : [.. ProjectStateChoice.All.Where(c => c.Word.Contains(q, StringComparison.OrdinalIgnoreCase))];
        Picked = Picked is not null && Choices.Contains(Picked) ? Picked : Choices.Count > 0 ? Choices[0] : null;
    }

    private void Reset()
    {
        (IsOpen, IsStatePicker, IsLinearOwnedState, Heading, Message, FilterText, Error, Choices, Picked) = (false, false, false, string.Empty, string.Empty, string.Empty, string.Empty, [], null);
        NotifyModes();
    }

    private void NotifyModes() { OnChanged(nameof(CanPickState)); OnChanged(nameof(IsConfirmingHide)); OnChanged(nameof(ConfirmText)); }
    private static bool Do(Action run) { run(); return true; }
    private static bool IsFinished(string? state) => string.Equals(state, "done", StringComparison.Ordinal) || string.Equals(state, "canceled", StringComparison.Ordinal) || string.Equals(state, "cancelled", StringComparison.Ordinal);
}
