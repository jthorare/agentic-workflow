using System.Globalization;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>A workflow's questions: their cards and their answers.</content>
internal sealed partial class NeedsYouViewModel
{
    // A workflow's question: the row's id is 'question:<slug>@<revision>:<occurrence>:<node>[:<item>]'. Its card stays while nothing on it changed.
    private NeedsYouCard? Question(NeedsYouRowView row, Dictionary<string, NeedsYouCard> previous)
    {
        if (!QuestionRowId.TryParse(row, out var target))
        {
            return null;
        }

        var offered = row.Choices ?? [];
        var key = QuestionKey(row, offered);
        if (previous.GetValueOrDefault(row.Id) is { } same && string.Equals(same.Key, key, StringComparison.Ordinal))
        {
            return _questions[row.Id] = same;
        }

        var card = Asked(
            row,
            key,
            offered,
            (shown, body) => Answer(
                new NeedsYouTap(row.Id, key, row.Title, shown, AsksOwner: true),
                target.Run,
                target.Node,
                body with { Item = target.Item, Ask = row.Ask }));
        return _questions[row.Id] = card;
    }

    // why: as for a decision, the risk (Sindri sends none, so it is risky) comes before every text an agent wrote
    private static string QuestionKey(NeedsYouRowView row, IReadOnlyList<string> offered) => string.Join(
        '\n',
        [row.Id, "risky", row.Ask?.ToString(CultureInfo.InvariantCulture), row.TakesText ? "words" : "choices", offered.Count.ToString(CultureInfo.InvariantCulture), .. offered, row.Title, row.Reason]);

    // It is answered with one of its choices, in words, or either when the row says so. Any of them can be a yes, so each asks. The row's 'ask' goes back
    // with the answer, so Sindri can tell a question that changed.
    private NeedsYouCard Asked(NeedsYouRowView row, string key, IReadOnlyList<string> offered, Func<string, AnswerQuestionBodyView, Task> answer)
    {
        var workflow = row.Id.Split(':')[1].Split('@')[0];
        NeedsYouCard? card = null;
        // why: a command runs only after the statement below has set card
        card = new NeedsYouCard(row.Title, row.Reason, Question: null, Buttons(offered, (label, choice) => answer(label, new AnswerQuestionBodyView(Text: null, Choice: choice))))
        {
            Id = row.Id,
            Key = key,
            Asks = row.Ask is { } ask ? $"ask {ask.ToString(CultureInfo.InvariantCulture)}" : $"title {row.Title}",
            Why = Why(row.Id),
            Context = Context(row, workflow),
            IsPlain = string.Equals(row.Reason, $"The workflow {workflow} asks.", StringComparison.Ordinal),
            SendReply = offered.Count > 0 && !row.TakesText
                ? null
                : new PhoneCommand(() => !card!.Draft.CanSend ? Task.CompletedTask : answer(PhoneLabels.SendAnswer, new AnswerQuestionBodyView(card.Reply))),
        };
        (card.Draft.IsOffered, card.Draft.IsOpen) = (card.TakesReply, card.TakesReply && offered.Count == 0);
        card.Draft.Turned = () => Panes.Update();   // why: beside the list its row says so too
        return card;
    }

    // One button for each choice, none of them marked: Sindri doesn't say which changes nothing. A button shows its choice on one line; the answer is the choice as it is.
    private static IReadOnlyList<NeedsYouChoice> Buttons(IReadOnlyList<string> offered, Func<string, string, Task> answer) => [.. offered.Select(choice =>
    {
        var label = string.Join(' ', choice.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        return new NeedsYouChoice(label, IsYes: false, new PhoneCommand(() => answer(label, choice)));
    })];

    private Task Answer(NeedsYouTap tap, string run, string node, AnswerQuestionBodyView body) => Send(
        tap,
        async () => await _api.AnswerQuestion(_address(), run, node, body, CancellationToken.None).ConfigureAwait(true) is { IsError: true } failed ? failed.Error : null);
}
