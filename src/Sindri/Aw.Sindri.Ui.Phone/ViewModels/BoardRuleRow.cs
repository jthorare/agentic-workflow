using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A rule in the board's settings.</summary>
/// <param name="Rule">The rule as read.</param>
/// <param name="Toggle">Pauses it, or lets it go on.</param>
/// <param name="Remove">Takes it off the board.</param>
internal sealed record BoardRuleRow(BoardBindingRowView Rule, PhoneCommand Toggle, PhoneCommand Remove)
{
    public string Title => BoardRules.Runs(Rule);

    public string Line => string.Concat(
        $"{BoardText.Clean(Rule.Column)} · {BoardRules.When(Rule)}",
        BoardText.Clean(Rule.OutcomeDestination) is { Length: > 0 } to ? $" · then to {to}" : string.Empty,
        Rule.Paused ? " · paused" : string.Empty);

    public string ToggleLabel => Rule.Paused ? "Resume" : "Pause";

    public string ToggleSpoken => $"{ToggleLabel} {Title} in {BoardText.Clean(Rule.Column)}";

    public string RemoveSpoken => $"Remove {Title} from {BoardText.Clean(Rule.Column)}";
}
