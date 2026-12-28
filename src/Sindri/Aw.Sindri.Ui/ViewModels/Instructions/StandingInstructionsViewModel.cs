using System.ComponentModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Instructions;

/// <summary>
/// Settings' standing instructions: the text for all agents and one for a chosen board, kept by Sindri. The view model lives as long
/// as the app, so typed text survives leaving the page and choosing another board.
/// </summary>
internal sealed class StandingInstructionsViewModel : ObservableObject
{
    private readonly Func<Uri?> _url;
    private readonly ISindriApi _api;
    private readonly Dictionary<string, StandingTextViewModel> _editors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private string? _selected;
    private int _reads;
    private bool _boardsRead;
    private string _boardsFailed = string.Empty;
    private string? _lost;

    internal StandingInstructionsViewModel(Func<Uri?> url, ISindriApi api)
    {
        (_url, _api) = (url, api);
        General = new StandingTextViewModel(url, api, board: null, Labels.InstructionsAllName);
    }

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    public string Title => Labels.InstructionsTitle;

    public string IntroText => Labels.InstructionsIntro;

    public string AllHeading => Labels.InstructionsAllHeading;

    public string BoardHeading => Labels.InstructionsBoardHeading;

    public string BoardIntroText => Labels.InstructionsBoardIntro;

    public string PickerName => Labels.InstructionsBoardPicker;

    public string NoBoardsText => Labels.InstructionsNoBoards;
#pragma warning restore CA1822, MA0041

    public StandingTextViewModel General { get; }

    /// <summary>The chosen board's text; null while there is no board.</summary>
    public StandingTextViewModel? Board => _selected is { } id ? _editors.GetValueOrDefault(id) : null;

    public IReadOnlyList<BoardChoice> Boards { get; private set; } = [];

    public BoardChoice? SelectedBoard
    {
        get => Boards.FirstOrDefault(b => string.Equals(b.Id, _selected, StringComparison.Ordinal));
        set
        {
            if (value is null || string.Equals(value.Id, _selected, StringComparison.Ordinal))
            {
                return;   // a picker that was given new rows writes null back
            }

            Choose(value.Id);
            BoardNote = string.Empty;
            NotifyBoards();
            _ = Refresh(CancellationToken.None);
        }
    }

    public bool HasBoards => Boards.Count > 0;

    public bool HasNoBoards => _boardsRead && Boards.Count == 0;

    /// <summary>What happened to the chosen board, when it was removed.</summary>
    public string BoardNote { get; private set; } = string.Empty;

    public bool HasBoardNote => BoardNote.Length > 0;

    /// <summary>Why the texts aren't shown or may be old; empty when the last read worked.</summary>
    public string StateText { get; private set; } = Labels.InstructionsReading;

    public bool HasState => StateText.Length > 0;

    public string KeptText
    {
        get
        {
            var kept = Boards.Where(b => !string.Equals(b.Id, _selected, StringComparison.Ordinal) && _editors.GetValueOrDefault(b.Id) is { IsDirty: true }).Select(static b => b.Name).ToList();
            return kept.Count == 0 ? string.Empty : Labels.InstructionsKeptFor(string.Join(", ", kept));
        }
    }

    public bool HasKept => KeptText.Length > 0;

    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (_url() is not { } address)
        {
            Say(Labels.InstructionsDown);
            return;
        }

        var read = ++_reads;
        await ReadBoards(address, read, cancellationToken).ConfigureAwait(true);
        if (read == _reads)
        {
            await ReadTexts(address, read, cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task ReadBoards(Uri address, int read, CancellationToken cancellationToken)
    {
        var boards = await _api.ListBoards(address, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;
        }

        _boardsFailed = boards.IsError ? Labels.InstructionsBoardsFailed(boards.Error) : string.Empty;
        if (boards.IsSuccess)
        {
            Apply(boards.Value.Boards ?? []);
        }
    }

    private async Task ReadTexts(Uri address, int read, CancellationToken cancellationToken)
    {
        var editor = Board is { IsGone: false } own ? own : null;
        var id = editor is null ? null : _selected;
        var (generalTurn, boardTurn) = (General.Turn, editor?.Turn ?? 0);
        var texts = await _api.StandingInstructions(address, id, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;
        }

        if (texts.IsError)
        {
            Say(Why(texts.Error));
            return;
        }

        General.Take(texts.Value.All, generalTurn, texts.Value.AllVersion);
        editor?.Take(texts.Value.Board, boardTurn, texts.Value.BoardVersion);
        Say(_boardsFailed);
    }

    /// <summary>Sindri stopped while the app runs: the page says so, and a read still under way is dropped.</summary>
    internal void Stopped()
    {
        _reads++;
        Say(Labels.InstructionsDown);
    }

    private static string Why(Error error)
    {
        if (error.IsNotFound())
        {
            return Labels.InstructionsOlder;
        }

        return string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) ? Labels.InstructionsDown : Labels.InstructionsReadFailed(error);
    }

    private void Say(string state)
    {
        StateText = state;
        OnChanged(nameof(StateText));
        OnChanged(nameof(HasState));
    }

    // The boards as they are now.
    private void Apply(IReadOnlyList<BoardRowView> live)
    {
        var rows = live.Select(b => new BoardChoice(b.Id, NameOf(b, live))).ToList();
        KeepRemoved(rows);
        if (_lost is { } back && live.Any(b => string.Equals(b.Id, back, StringComparison.Ordinal)))
        {
            (_lost, BoardNote) = (null, string.Empty);
        }

        if (_selected is { } chosen && !rows.Exists(r => string.Equals(r.Id, chosen, StringComparison.Ordinal)))
        {
            BoardNote = Labels.InstructionsBoardGone(_names.GetValueOrDefault(chosen, chosen));
            (_lost, _selected) = (chosen, null);
        }

        Rename(live);
        if (!rows.SequenceEqual(Boards))
        {
            Boards = rows;
        }

        _boardsRead = true;
        if (_selected is null && Boards.Count > 0)
        {
            Choose(Boards[0].Id);
        }

        NotifyBoards();
    }

    // A removed board stays in the picker while its text is unsaved, so the words can still be copied.
    private void KeepRemoved(List<BoardChoice> rows)
    {
        var live = rows.Select(static r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, editor) in _editors.ToList())
        {
            editor.IsGone = !live.Contains(id);
            if (editor.IsGone && editor.IsDirty)
            {
                rows.Add(new BoardChoice(id, Labels.InstructionsRemovedBoard(_names.GetValueOrDefault(id, id))));
            }
            else if (editor.IsGone)
            {
                _ = _editors.Remove(id);
            }
        }
    }

    private void Rename(IReadOnlyList<BoardRowView> live)
    {
        foreach (var board in live)
        {
            _names[board.Id] = NameOf(board, live);
            if (_editors.GetValueOrDefault(board.Id) is { } editor)
            {
                editor.Name = Labels.InstructionsBoardName(_names[board.Id]);
            }
        }
    }

    private static string NameOf(BoardRowView board, IReadOnlyList<BoardRowView> all) =>
        all.Count(b => string.Equals(b.Name, board.Name, StringComparison.Ordinal)) > 1 ? $"{board.Name} ({board.Repo ?? board.Id})" : board.Name;

    private void Choose(string id)
    {
        _selected = id;
        if (!_editors.ContainsKey(id))
        {
            var editor = new StandingTextViewModel(_url, _api, id, Labels.InstructionsBoardName(_names.GetValueOrDefault(id, id)));
            editor.PropertyChanged += OnEditorChanged;
            _editors[id] = editor;
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(StandingTextViewModel.IsDirty), StringComparison.Ordinal))
        {
            OnChanged(nameof(KeptText));
            OnChanged(nameof(HasKept));
        }
    }

    private void NotifyBoards()
    {
        OnChanged(nameof(Boards));
        OnChanged(nameof(SelectedBoard));
        OnChanged(nameof(Board));
        OnChanged(nameof(HasBoards));
        OnChanged(nameof(HasNoBoards));
        OnChanged(nameof(BoardNote));
        OnChanged(nameof(HasBoardNote));
        OnChanged(nameof(KeptText));
        OnChanged(nameof(HasKept));
    }
}
