using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>One pull request in the list. It stays the same row, and so the same button, while its words change.</summary>
internal sealed class PhoneReviewRow : ObservableObject, IListRow
{
    /// <summary>A pull request of which only the number is known yet.</summary>
    /// <param name="id">"owner/name#42".</param>
    /// <param name="open">Opens it.</param>
    internal PhoneReviewRow(string id, PhoneCommand open)
    {
        (Id, Open, Title) = (id, open, id);
        Say();
    }

    public string Id { get; }

    public PhoneCommand Open { get; }

    public string Title { get; private set => Set(ref field, value); }

    /// <summary>Gets why it waits, the CI, the decision and the required checks: a colour never says anything alone.</summary>
    public IReadOnlyList<PhoneChip> Chips { get; private set => Set(ref field, value); } = [];

    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    public bool IsOn
    {
        get;
        internal set
        {
            Set(ref field, value);
            Say();
        }
    }

    /// <summary>Gets what VoiceOver reads.</summary>
    public string Spoken { get; private set => Set(ref field, value); } = string.Empty;

    internal void Show(ReviewRowView row, bool isYours, DateTimeOffset now)
    {
        Title = UntrustedText.Line(row.Title);
        ShowChips(ChipsOf(row));
        var author = isYours ? Labels.ReviewsYou : UntrustedText.Line(row.Author);
        var comments = row.CommentCount is > 0 and var count ? Labels.ReviewsCommentsName(count) : string.Empty;
        string[] facts = [Id, author, Labels.ReviewsAge(now - row.OpenedAt), comments];
        Summary = string.Join(" · ", facts.Where(static f => f.Length > 0));
        Say();
    }

    /// <summary>Shows what the pull request's own page says, for one that the list doesn't hold.</summary>
    /// <param name="pr">The pull request.</param>
    internal void Show(ReviewPrView pr)
    {
        Title = UntrustedText.Line(pr.Title);
        ShowChips([new(pr.State, PhoneTone.Neutral)]);
        Summary = $"{Id} · {(pr.Yours ? Labels.ReviewsYou : UntrustedText.Line(pr.Author))}";
        Say();
    }

    private void ShowChips(List<PhoneChip> chips) => Chips = chips.SequenceEqual(Chips) ? Chips : chips;

    private static List<PhoneChip> ChipsOf(ReviewRowView row)
    {
        List<PhoneChip> chips = [];
        if (row.Draft)
        {
            chips.Add(new(Labels.ReviewsDraft, PhoneTone.Neutral));
        }

        if (row.WaitingText is { Length: > 0 } waits)
        {
            chips.Add(new(UntrustedText.Line(waits), PhoneTone.Primary));
        }

        chips.Add(ReviewWords.Ci(row.Ci));
        if (ReviewWords.Decision(row.Decision) is { } decision)
        {
            chips.Add(decision);
        }

        if (row is { RequiredOpen: > 0, RequiredText.Length: > 0 })
        {
            chips.Add(new("Checks: " + UntrustedText.Line(row.RequiredText), PhoneTone.Warning));
        }

        return chips;
    }

    private void Say()
    {
        string[] said = [Title, .. Chips.Select(static c => c.Text), Summary, IsOn ? "selected" : string.Empty];
        Spoken = string.Join(", ", said.Where(static t => t.Length > 0));
    }
}
