using System.Globalization;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>A workflow's questions: their cards and their answers.</content>
internal sealed partial class NeedsYouViewModel
{
    // A workflow's question: the row's id is 'question:<slug>@<revision>:<occurrence>:<node>[:<item>]'. Its card stays while nothing on it changed.
    private NeedsYouCard? Question(NeedsYouRowView row, Dictionary<string, NeedsYouCard> previous)
    {
        if (!string.Equals(row.AnswerKind, "text", StringComparison.Ordinal) || row.Id.Split(':') is not ["question", var at, var occurrence, var node, .. var rest])
        {
            return null;
        }

        int? item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var offered = row.Choices ?? [];
        var key = QuestionKey(row, offered);
        if (previous.GetValueOrDefault(row.Id) is { } same && string.Equals(same.Key, key, StringComparison.Ordinal))
        {
            return _questions[row.Id] = same;
        }

        var run = $"{at}:{occurrence}";
        var card = Asked(row, key, offered, (shown, body) => Answer(new NeedsYouTap(row.Id, key, row.Title, shown, AsksOwner: true), run, node, body with { Item = item, Ask = row.Ask }));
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
        NeedsYouCard? card = null;
        // why: a command runs only after the statement below has set card
        card = new NeedsYouCard(row.Title, row.Reason, Question: null, Buttons(offered, (label, choice) => answer(label, new AnswerQuestionBodyView(Text: null, Choice: choice))))
        {
            Id = row.Id,
            Key = key,
            Asks = row.Ask is { } ask ? $"ask {ask.ToString(CultureInfo.InvariantCulture)}" : $"title {row.Title}",
            Why = Why(row.Id),
            Going = Going(row.Id),
            SendReply = offered.Count > 0 && !row.TakesText
                ? null
                : new PhoneCommand(() => !card!.Draft.CanSend ? Task.CompletedTask : answer(PhoneLabels.SendAnswer, new AnswerQuestionBodyView(card.Reply))),
        };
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
