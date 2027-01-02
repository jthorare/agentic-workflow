using System.Globalization;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <content>The guide and the panels.</content>
internal sealed partial class PhoneReviewDetailViewModel
{
    private const string Checks = "requiredChecks";
    private const int MostFiles = 12;

    /// <summary>Gets what to read, the most important first.</summary>
    public IReadOnlyList<PhoneGuideSection> Guide { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets who ordered the guide.</summary>
    public string GuideSource { get; private set => Set(ref field, value); } = string.Empty;

    public IReadOnlyList<PhoneReviewPanel> Panels { get; private set => Set(ref field, value); } = [];

    private void ShowGuide(ReviewPage page)
    {
        if (page.Guide is { Sections.Count: > 0 } guide)
        {
            GuideSource = string.Equals(guide.Source, "jev", StringComparison.Ordinal) && guide.Model is { Length: > 0 } model
                ? "Ordered by " + UntrustedText.Line(model)
                : "Ordered by Sindri's rules";
            Guide = [.. guide.Sections.Select(Section)];
            return;
        }

        GuideSource = "No guide for this pull request. These are its files.";
        Guide = [.. page.Diff.Groups.Select(g => new PhoneGuideSection(
            UntrustedText.Line(g.Name),
            Labels.ReviewFiles(g.Files.Count),
            Risks: null,
            FilesOf(g.Files.Select(static f => f.Path)),
            MoreThan(g.Files.Count),
            IsFirst: false))];
    }

    private PhoneGuideSection Section(ReviewGuideSectionView served) => new(
        UntrustedText.Line(served.Title),
        UntrustedText.Block(served.Summary),
        served.Risks.Count == 0 ? null : string.Join('\n', served.Risks.Select(UntrustedText.Line)),
        FilesOf(served.Paths),
        MoreThan(served.Paths.Count),
        string.Equals(served.Key, "mustReview", StringComparison.Ordinal));

    private List<PhoneGuideFile> FilesOf(IEnumerable<string> paths) =>
        [.. paths.Take(MostFiles).Select(p => new PhoneGuideFile(UntrustedText.Line(p), new PhoneCommand(() => GoTo(p))))];

    private static string? MoreThan(int files) =>
        files > MostFiles ? string.Create(CultureInfo.InvariantCulture, $"and {files - MostFiles} more in the diff") : null;

    private void GoTo(string path)
    {
        Turn(ReviewPart.Diff);
        Said = Diff.Go(path) ? null : $"{UntrustedText.Line(path)} isn't in the diff that was read.";
    }

    private void ShowPanels(ReviewPage page)
    {
        var strip = page.Strip.GroupBy(static s => s.Panel, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First().Text, StringComparer.Ordinal);
        List<PhoneReviewPanel> panels = [];
        foreach (var served in page.Panels)
        {
            var panel = Panels.FirstOrDefault(p => string.Equals(p.Id, served.Id, StringComparison.Ordinal))
                ?? new PhoneReviewPanel(served.Id, ReviewPanelViewModel.TitleOf(served.Id), string.Equals(served.Id, Checks, StringComparison.Ordinal));
            var lines = LinesOf(served);
            var note = served.Text is { Length: > 0 } text ? UntrustedText.Block(text) : lines.Count == 0 ? "Nothing here." : null;
            var summary = strip.GetValueOrDefault(served.Id) ?? (lines.Count == 0 ? "none" : lines.Count.ToString(CultureInfo.InvariantCulture));
            panel.Show(UntrustedText.Line(summary), note, lines);
            panels.Add(panel);
        }

        // why: new panels are new buttons, and one replaced between a finger's press and its lift loses the tap
        Panels = panels.SequenceEqual(Panels) ? Panels : panels;
    }

    private List<PhoneReviewLine> LinesOf(ReviewPanelView panel) => panel.Id switch
    {
        Checks => [.. (panel.Data.Checks ?? []).Select(CheckLine)],
        "docMap" => [.. ClaimLines(panel.Data), .. (panel.Data.Doc?.Items ?? []).SelectMany(Flat).Select(DocLine)],
        "testPlan" => [.. (panel.Data.Rows ?? []).Select(TestLine)],
        "ci" => [.. (panel.Data.Runs ?? []).Select(RunLine)],
        "evidence" => [.. (panel.Data.Items ?? []).Select(EvidenceLine)],
        "risk" => [.. (panel.Data.Hits ?? []).Select(RiskLine)],
        "conversation" => [.. (panel.Data.Threads ?? []).Select(ThreadLine)],
        _ => [],
    };

    private static PhoneReviewLine TestLine(ReviewTestRowView row) =>
        new(UntrustedText.Line(row.Text), row.Id, row.Ticked ? new("ticked", PhoneTone.Ok) : new("not ticked", PhoneTone.Neutral));

    private static PhoneReviewLine RiskLine(ReviewRiskHitView hit) =>
        new(UntrustedText.Line(hit.Path), UntrustedText.Line(hit.Why), new("risky", PhoneTone.Warning));

    private static PhoneReviewLine RunLine(ReviewRunView run) =>
        new(UntrustedText.Line(run.Name), "on " + run.Sha7, ReviewWords.Run(run.Status, run.Conclusion)) { Address = BoardText.HttpsLink(run.Url) };

    private static PhoneReviewLine EvidenceLine(ReviewEvidenceView item) =>
        new(UntrustedText.Line(item.Label), UntrustedText.Line(item.Kind)) { Address = item.Url is { } url ? BoardText.HttpsLink(url) : null };

    private static IEnumerable<PhoneReviewLine> ClaimLines(ReviewPanelData data) => (data.Claims ?? [])
        .Select(static c => new PhoneReviewLine(
            UntrustedText.Line(c.Ref),
            c.Error is { } error ? UntrustedText.Line(error) : "claimed by this pull request",
            new(c.State, c.Error is null ? PhoneTone.Neutral : PhoneTone.Warning)));

    private static IEnumerable<ReviewDocItemView> Flat(ReviewDocItemView item) => item.Items.SelectMany(Flat).Prepend(item);

    private PhoneReviewLine CheckLine(ReviewCheckView check)
    {
        var (title, detail) = (UntrustedText.Line(check.Title), check.Detail is { } why ? UntrustedText.Line(why) : string.Empty);
        var source = new ReviewFixSource("check", title, Labels.ReviewFixCheckText(title, detail)) { SourceId = check.Id };
        return new PhoneReviewLine(title, detail, ReviewWords.Check(check.Status)) { Fix = check.FixTask ? new PhoneCommand(() => Comment(source)) : null };
    }

    private PhoneReviewLine DocLine(ReviewDocItemView item)
    {
        var title = UntrustedText.Line(item.Title);
        var chip = item.ClaimedHere ? new PhoneChip(Labels.ReviewDocThisPr, PhoneTone.Primary)
            : item.Unclaimed ? new PhoneChip(Labels.ReviewDocUnclaimed, PhoneTone.Warning) : null;
        var source = new ReviewFixSource("requirement", title, Labels.ReviewFixRequirementText(item.Id, title, "the design doc")) { SourceId = item.Id };
        return new PhoneReviewLine(title, string.Join(", ", item.ClaimedBy.Select(static c => UntrustedText.Line(c.Text)).Prepend(item.Id)), chip)
        {
            Fix = item.FixTask ? new PhoneCommand(() => Comment(source)) : null,
        };
    }

    private static PhoneReviewLine ThreadLine(ReviewThreadView thread)
    {
        var where = thread.Path is not { Length: > 0 } path ? "On the pull request"
            : thread.Line is { } line ? string.Create(CultureInfo.InvariantCulture, $"{UntrustedText.Line(path)}:{line}") : UntrustedText.Line(path);
        var words = string.Join("\n\n", thread.Comments.Select(static c => $"{UntrustedText.Line(c.Author)}: {UntrustedText.Block(c.Body)}"));
        var state = thread.Resolved ? "resolved" : thread.Outdated ? "outdated" : "open";
        return new PhoneReviewLine(where, words, new(state, thread.Resolved ? PhoneTone.Ok : PhoneTone.Neutral));
    }
}
