using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The owner's standing instructions: one text for every agent, and one per board. What is typed stays through a lost link, a fold and another
/// scope, until it is saved or the person throws it away.
/// </summary>
internal sealed partial class StandingInstructionsViewModel : ObservableObject
{
    /// <summary>The most characters the computer takes.</summary>
    internal const int MaxLength = 4000;

    private const int Warns = 3600;
    private const string EveryAgent = "Every agent";

    private readonly MatePorts _ports;
    private readonly Dictionary<string, InstructionsText> _texts = new(StringComparer.Ordinal);
    private IReadOnlyList<BoardRowView> _boards = [];
    private BoardRowView? _board; // null: the text for every agent

    /// <summary>The editor of one computer's instructions.</summary>
    /// <param name="ports">The computer.</param>
    internal StandingInstructionsViewModel(MatePorts ports)
    {
        _ports = ports;
        Reload = new PhoneCommand(Read);
        ToggleScopes = new PhoneCommand(() => ShowsScopes = !ShowsScopes);
        Save = new PhoneCommand(() => CanSave ? Write(Draft.Trim()) : Task.CompletedTask);
        Clear = new PhoneCommand(() => IsClearing = CanClear);
        KeepText = new PhoneCommand(() => IsClearing = false);
        ConfirmClear = new PhoneCommand(() => IsClearing ? Write(string.Empty) : Task.CompletedTask);
        UseTheirs = new PhoneCommand(TakeTheirs);
        DrawScopes();
    }

    /// <summary>Gets what reads the text again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets what opens or closes the list of scopes.</summary>
    public PhoneCommand ToggleScopes { get; }

    /// <summary>Gets what confirms and saves the typed text.</summary>
    public PhoneCommand Save { get; }

    /// <summary>Gets what asks whether the text may go.</summary>
    public PhoneCommand Clear { get; }

    /// <summary>Gets the no to that.</summary>
    public PhoneCommand KeepText { get; }

    /// <summary>Gets the yes to that.</summary>
    public PhoneCommand ConfirmClear { get; }

    /// <summary>Gets what puts the computer's newer text in the box.</summary>
    public PhoneCommand UseTheirs { get; }

    /// <summary>Gets whom the text is for.</summary>
    public string Scope => _board is { } board ? NameOf(board) : EveryAgent;

    /// <summary>Gets the words of the button that changes it.</summary>
    public string ScopeName => $"For {(_board is null ? "every agent" : Scope)} · change";

    /// <summary>Gets whom a text can be for.</summary>
    public IReadOnlyList<PhoneChoice> Scopes { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether that list is open.</summary>
    public bool ShowsScopes { get; private set => Set(ref field, value); }

    /// <summary>Gets or sets what is typed.</summary>
    public string Draft
    {
        get => Text.Draft;
        set
        {
            if (Text.IsRead && !string.Equals(Text.Draft, value ?? string.Empty, StringComparison.Ordinal))
            {
                Text.Draft = value ?? string.Empty;
                Status = null;
                Retell();
            }
        }
    }

    /// <summary>Gets how long the text is, of what it may be.</summary>
    public string Count => Draft.Trim().Length > MaxLength
        ? string.Create(CultureInfo.InvariantCulture, $"{Draft.Trim().Length - MaxLength:N0} characters too long")
        : string.Create(CultureInfo.InvariantCulture, $"{Draft.Trim().Length:N0} of {MaxLength:N0} characters");

    /// <summary>Gets a value indicating whether the text is near or over the most it may be.</summary>
    public bool IsLong => Draft.Trim().Length >= Warns;

    /// <summary>Gets a value indicating whether the first read of this text is on its way.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the text can be typed in.</summary>
    public bool CanEdit => Text.IsRead && !IsSaving;

    /// <summary>Gets a value indicating whether a save is on its way.</summary>
    public bool IsSaving
    {
        get;
        private set
        {
            Set(ref field, value);
            Retell();
        }
    }

    /// <summary>Gets a value indicating whether nothing is set yet, so that the page says what this is for.</summary>
    public bool IsUnset => Text is { IsRead: true, Saved.Length: 0 };

    /// <summary>Gets a value indicating whether the typed text can be saved.</summary>
    public bool CanSave => CanEdit && Text.IsDirty && Draft.Trim().Length is > 0 and <= MaxLength && _ports.Gate.Guidance is null;

    /// <summary>Gets a value indicating whether there is a text to clear. Typed words come first: a clear would throw them away too.</summary>
    public bool CanClear => CanEdit && Text.Saved.Length > 0 && (!Text.IsDirty || string.IsNullOrWhiteSpace(Draft)) && _ports.Gate.Guidance is null;

    /// <summary>Gets a value indicating whether the question before a clear shows.</summary>
    public bool IsClearing { get; private set => Set(ref field, value); }

    /// <summary>Gets what the clear throws away, in words.</summary>
    public string ClearQuestion => $"Clear the instructions for {(_board is null ? "every agent" : Scope)}?";

    /// <summary>Gets the line about the owner's check.</summary>
    public string Check => _ports.Gate.Guidance ?? $"{_ports.Gate.Label} to save.";

    /// <summary>Gets what went wrong, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what became of the last save, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>Gets the computer's newer text after a save that came too late, or null. An empty text was cleared there.</summary>
    public string? Theirs { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether any text here is not saved.</summary>
    internal bool IsDirty => _texts.Values.Any(static t => t.IsDirty);

    private InstructionsText Text => TextOf(_board?.Id);

    /// <summary>Throws away what is typed and not saved.</summary>
    internal void Discard()
    {
        foreach (var text in _texts.Values)
        {
            text.Discard();
        }

        (Theirs, Status, Problem) = (null, null, null);
        Retell();
    }

    private static string NameOf(BoardRowView board) => VisibleText.Clean(board.Name) is { Length: > 0 } name ? name : board.Id;

    private InstructionsText TextOf(string? board)
    {
        var key = board ?? string.Empty;
        if (!_texts.TryGetValue(key, out var text))
        {
            _texts[key] = text = new InstructionsText();
        }

        return text;
    }

    private void Choose(BoardRowView? board)
    {
        if (IsSaving)
        {
            return;
        }

        _board = board;
        (ShowsScopes, IsClearing, Theirs, Status, Problem) = (false, false, null, null, null);
        DrawScopes();
        Retell();
        _ = Reload.Fresh();
    }

    private void DrawScopes() => Scopes =
    [
        new(EveryAgent, _board is null, new PhoneCommand(() => Choose(board: null))),
        .. _boards.Select(b => new PhoneChoice(NameOf(b), string.Equals(b.Id, _board?.Id, StringComparison.Ordinal), new PhoneCommand(() => Choose(b)))),
    ];

    private void Retell()
    {
        foreach (var name in (string[])
        [
            nameof(Scope), nameof(ScopeName), nameof(Draft), nameof(Count), nameof(IsLong), nameof(CanEdit), nameof(IsUnset),
            nameof(CanSave), nameof(CanClear), nameof(ClearQuestion), nameof(Check),
        ])
        {
            OnChanged(name);
        }
    }
}
