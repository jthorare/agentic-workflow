using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.NeedsYou;

public static partial class NeedsYouRows
{
    /// <summary>The row of a card that Auto-move stopped: which card, how often it went round, and that a move by hand starts it again.</summary>
    /// <param name="card">The card.</param>
    /// <param name="why">The sentence the card shows.</param>
    /// <param name="since">When it stopped.</param>
    /// <param name="scrubber">Scrubs the card's title.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForCardStopped(BoardCardRow card, string why, DateTimeOffset since, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(card);
        var cli = CliForm.Parse("sindri board card show <card>").Bind(form => form.Fill("card", card.Id));
        if (cli.IsError)
        {
            return cli.Error;
        }

        return new NeedsYouRow(
            NeedsYouRowIds.CardStopped(card.Id),
            NeedsYouKind.CardStopped,
            "Auto-move stopped",
            new NeedsYouSubject(SubjectKind.Card, SubjectId.From(card.Id.Value)),
            Item: null,
            SafeText.Clean(scrubber, card.Title, 120),
            SafeText.Clean(scrubber, why, 300),
            Repo: null,
            Urgency.Colour,
            since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.Card(card.Board, card.Id), "Open the card"));
    }
}
