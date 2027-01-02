using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A card's notes, priority, due date and labels. Only what was changed is sent, so what somebody else wrote meanwhile stays.</summary>
internal sealed class EditCardSheet : BoardSheet
{
    private readonly string _card;
    private (string Notes, string Priority, string Due, string Labels) _saved;

    internal EditCardSheet(PhoneBoardCard card, BoardSheetPorts ports)
        : base("Edit card", ports)
    {
        _card = card.Id;
        Heading = card.Title;
        var stored = card.Facts.Stored;
        _saved = (BoardText.CleanLines(stored?.Notes), BoardText.Clean(stored?.Priority), BoardText.Clean(stored?.Due), BoardText.Clean(stored?.Labels));
        (Notes, Priority, Due, Labels) = _saved;
        Save = new PhoneCommand(() => Busy(Send));
    }

    public string Heading { get; }

    public string Notes { get; set => Set(ref field, value ?? string.Empty); }

    public string Priority { get; set => Set(ref field, value ?? string.Empty); }

    public string Due { get; set => Set(ref field, value ?? string.Empty); }

    public string Labels { get; set => Set(ref field, value ?? string.Empty); }

    public PhoneCommand Save { get; }

    internal override bool IsDirty => (Notes, Priority, Due, Labels) != _saved;

    private async Task Send()
    {
        if (!IsDirty)
        {
            Leave();
            return;
        }

        var typed = (Notes, Priority, Due, Labels);
        var body = new SetBoardCardDetailsBody(
            _card, Changed(typed.Notes, _saved.Notes), Changed(typed.Priority, _saved.Priority),
                Changed(typed.Due, _saved.Due), Changed(typed.Labels, _saved.Labels));
        if (await Send(() => Api.SetBoardCardDetails(Address, body, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            _saved = typed;
            Leave();
        }
    }

    private static string? Changed(string now, string before) => string.Equals(now, before, StringComparison.Ordinal) ? null : now;
}
