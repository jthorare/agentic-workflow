using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a board does by itself, and the way to archive it. Each change makes the computer act without a person, so each one asks the owner first.</summary>
internal sealed class BoardSettingsSheet : BoardSheet
{
    private const string Keep = "Keep column";

    private readonly BoardRowView _board;

    internal BoardSettingsSheet(BoardRowView board, BoardSheetPorts ports)
        : base("Board settings", ports)
    {
        _board = board;
        AutoMove = board.AutoMove;
        var columns = board.Columns ?? [];
        var first = columns.Count > 0 ? columns[0] : string.Empty;
        (Column, When, Then) = (
            new PickOne("Column", columns, first),
            new PickOne("When a card", [Labels.BoardTriggerEnter, Labels.BoardTriggerExit], Labels.BoardTriggerEnter),
            new PickOne("When it succeeds, move the card to", [Keep, .. columns], Keep));
        Again = new PhoneCommand(Load);
        ToggleAutoMove = new PhoneCommand(() => Busy(SendAutoMove));
        Save = new PhoneCommand(() => Busy(SendRule));
        AskArchive = new PhoneCommand(() => AsksArchive = true);
        KeepBoard = new PhoneCommand(() => AsksArchive = false);
        Archive = new PhoneCommand(() => Busy(SendArchive));
    }

    public string Heading => BoardText.Clean(_board.Name);

    public bool AutoMove
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(AutoMoveLabel));
            OnChanged(nameof(AutoMoveLine));
        }
    }

    public string AutoMoveLabel => AutoMove ? "Turn Auto-move off" : "Turn Auto-move on";

    public string AutoMoveLine => AutoMove ? "On. A card moves when its workflow succeeds." : "Off. Cards stay until a person moves them.";

    /// <summary>Gets what runs in each column.</summary>
    public IReadOnlyList<BoardRuleRow> Rules { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the rules were read and there is none.</summary>
    public bool HasNoRules { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the rules couldn't be read.</summary>
    public bool IsUnread { get; private set => Set(ref field, value); }

    /// <summary>Gets the circles the rules form, which would go on without end, or null.</summary>
    public string? Circles { get; private set => Set(ref field, value); }

    public PickOne Column { get; }

    public PickOne When { get; }

    public PickOne Then { get; }

    public string Workflow
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanSave));
        }
    } = string.Empty;

    public bool CanSave => !string.IsNullOrWhiteSpace(Workflow);

    public bool AsksArchive { get; private set => Set(ref field, value); }

    public PhoneCommand Again { get; }

    public PhoneCommand ToggleAutoMove { get; }

    public PhoneCommand Save { get; }

    public PhoneCommand AskArchive { get; }

    public PhoneCommand KeepBoard { get; }

    public PhoneCommand Archive { get; }

    internal override bool IsDirty => CanSave;

    internal override Task Load() => Busy(Read);

    private async Task Read()
    {
        var read = await Api.ListBoardBindings(Address, _board.Id, CancellationToken.None).ConfigureAwait(true);
        IsUnread = read.IsError;
        if (read.IsError)
        {
            Problem = Explain(read.Error);
            return;
        }

        AutoMove = read.Value.AutoMove;
        Rules = [.. BoardRules.Of(read.Value).Select(Row)];
        HasNoRules = Rules.Count == 0;
        Circles = read.Value is { AutoMove: true, Circles: { Count: > 0 } circles } ? string.Join('\n', circles.Select(static c => BoardText.Clean(c))) : null;
    }

    private BoardRuleRow Row(BoardBindingRowView rule) => new(
        rule,
        new PhoneCommand(() => Busy(() => SendState(rule, !rule.Paused, disabled: false, rule.Paused ? "Resume workflow" : "Pause workflow"))),
        new PhoneCommand(() => Busy(() => SendState(rule, paused: false, disabled: true, "Remove workflow"))));

    private WriteTarget About(string what, string summary) => new($"{what} on {Heading}", ShortSha: null, summary);

    private async Task SendAutoMove()
    {
        var on = !AutoMove;
        if (await Confirmed(About("Auto-move", on ? "Turn on" : "Turn off")).ConfigureAwait(true)
            && await Send(() => Api.SetBoardSettings(Address, _board.Id, on, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            await Done(on ? "Auto-move is on." : "Auto-move is off.").ConfigureAwait(true);
        }
    }

    private async Task SendState(BoardBindingRowView rule, bool paused, bool disabled, string summary)
    {
        var what = $"{BoardRules.Runs(rule)} in {BoardText.Clean(rule.Column)}";
        if (await Confirmed(About(what, summary)).ConfigureAwait(true)
            && await Send(() => Api.SetBoardBindingState(Address, _board.Id,
                rule.Id, new SetBoardBindingStateBody(paused, disabled), CancellationToken.None))
                .ConfigureAwait(true) is not null)
        {
            await Done(disabled ? $"Removed {what}." : paused ? $"Paused {what}." : $"Resumed {what}.").ConfigureAwait(true);
        }
    }

    private async Task SendRule()
    {
        var workflow = BoardText.Clean(Workflow).Trim();
        if (workflow.Length == 0 || Column.Value.Length == 0)
        {
            Problem = "Name the workflow.";
            return;
        }

        var body = new SaveBoardBindingBody(
            Column.Value,
            string.Equals(When.Value, Labels.BoardTriggerExit, StringComparison.Ordinal) ? "exit" : "enter",
            workflow,
            OutcomeDestination: string.Equals(Then.Value, Keep, StringComparison.Ordinal) ? null : Then.Value);
        if (await Confirmed(About($"{workflow} in {body.Column}", "Run workflow")).ConfigureAwait(true)
            && await Send(() => Api.SaveBoardBinding(Address, _board.Id, body, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            Workflow = string.Empty;
            await Done($"{workflow} now runs in {body.Column}.").ConfigureAwait(true);
        }
    }

    private async Task SendArchive()
    {
        if (await Confirmed(new WriteTarget(Heading, ShortSha: null, "Archive board")).ConfigureAwait(true)
            && await Send(() => Api.ArchiveBoard(Address, _board.Id, archived: true, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            Workflow = string.Empty;
            Leave();
        }
    }

    // why: the write counted, also when the rules can't be read after it
    private async Task Done(string note)
    {
        await Read().ConfigureAwait(true);
        Note = note;
    }
}
