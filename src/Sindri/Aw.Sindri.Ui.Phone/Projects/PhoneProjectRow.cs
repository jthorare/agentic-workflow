using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>One project in the list. It stays the same row, and so the same button, while its words change.</summary>
/// <param name="id">The project.</param>
/// <param name="open">Opens it.</param>
internal sealed class PhoneProjectRow(string id, PhoneCommand open) : ObservableObject, IListRow
{
    public string Id { get; } = id;

    public PhoneCommand Open { get; } = open;

    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the state, the health in words and whether it waits on the owner: a colour never says anything alone.</summary>
    public IReadOnlyList<PhoneChip> Chips { get; private set => Set(ref field, value); } = [];

    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    public double? Progress { get; private set => Set(ref field, value); }

    public string ProgressText { get; private set => Set(ref field, value); } = string.Empty;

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

    internal void Show(ProjectCardView card, DateTimeOffset now)
    {
        Title = UntrustedText.Line(card.Name);
        var chips = ChipsOf(card);
        Chips = chips.SequenceEqual(Chips) ? Chips : chips;
        Summary = string.Join(" · ", Facts(card, now));
        (Progress, ProgressText) = (ProjectWords.Progress(card), ProjectWords.ProgressText(card));
        Say();
    }

    private static List<PhoneChip> ChipsOf(ProjectCardView card)
    {
        List<PhoneChip> chips = [new(Labels.ProjectStateWord(card.State), PhoneTone.Neutral)];
        if (ProjectWords.HealthOf(card) is { } health)
        {
            chips.Add(new(Labels.ProjectHealthGroup(health), ProjectWords.Tone(health)));
        }

        if (ProjectRows.WaitsOnYou(card.Truth))
        {
            chips.Add(new("Waits on you", PhoneTone.Primary));
        }

        return chips;
    }

    private static IEnumerable<string> Facts(ProjectCardView card, DateTimeOffset now)
    {
        if (card.Lead is { } lead)
        {
            yield return Labels.ProjectLead(lead.You, lead.Name is null ? null : UntrustedText.Line(lead.Name));
        }

        if (ProjectRows.Target(card.Target, DateOnly.FromDateTime(now.DateTime)) is { Text.Length: > 0 } target)
        {
            yield return "Target " + target.Text;
        }

        if (card.Truth is { OpenPrs.Count: > 0 } truth)
        {
            yield return Labels.ProjectOpenPrs(truth.OpenPrs.Count);
        }

        if (card.LastActivity is { } at)
        {
            yield return Labels.ProjectActiveOn(now - at);
        }
    }

    private void Say()
    {
        string[] said = [Title, .. Chips.Select(static c => c.Text), ProgressText, Summary, IsOn ? "selected" : string.Empty];
        Spoken = string.Join(", ", said.Where(static t => t.Length > 0));
    }
}
