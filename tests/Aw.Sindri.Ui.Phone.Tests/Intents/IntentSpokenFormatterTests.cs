using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.Intents;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Tests for <see cref="IntentSpokenFormatter"/> verifying D5 unredacted work titles, <see cref="IRedactor"/> scrubbing, multi-Mac naming, zero-item phrasing, and bounds.</summary>
[Trait("Lane", "unit")]
public sealed class IntentSpokenFormatterTests
{
    [Fact]
    public void IntentSpokenFormatter_scrubs_secrets_speaks_computer_name_and_handles_zero_items()
    {
        var formatter = new IntentSpokenFormatter();
        AssertScrubbedNeedsYou(formatter);
        AssertZeroItemPhrasing(formatter);
    }

    [Fact]
    public void IntentSpokenFormatter_replaces_blocked_redaction_with_placeholder()
    {
        var formatter = new IntentSpokenFormatter(new BlockingRedactor());
        Assert.Equal("[REDACTED]", formatter.Scrub("raw secret payload"));
    }

    private static void AssertScrubbedNeedsYou(IntentSpokenFormatter formatter)
    {
        var rows = Enumerable.Range(1, 7).Select(MakeRow).ToList();
        var formatted = formatter.FormatNeedsYou(rows, "studio", "studio-mac", multiComputer: true);
        Assert.True(formatted.Ok);
        Assert.Contains("on studio-mac", formatted.Spoken, StringComparison.Ordinal);
        Assert.Contains("Deploy checkout", formatted.Spoken, StringComparison.Ordinal);
        Assert.DoesNotContain("ghp_" + new string('a', 8), formatted.Spoken, StringComparison.Ordinal);
        Assert.True(formatted.Spoken.Length <= IntentSpokenFormatter.MaxSpokenChars);
        Assert.NotNull(formatted.Items);
        Assert.Equal(IntentSpokenFormatter.MaxItems, formatted.Items.Count);
        Assert.All(formatted.Items, static item =>
        {
            Assert.DoesNotContain("ghp_", item.Title, StringComparison.Ordinal);
            Assert.DoesNotContain("sk_live_", item.Subtitle ?? string.Empty, StringComparison.Ordinal);
        });
    }

    private static void AssertZeroItemPhrasing(IntentSpokenFormatter formatter)
    {
        var zeroNeeds = formatter.FormatNeedsYou([], "studio", "studio-mac", multiComputer: false);
        Assert.Equal("No items waiting on studio-mac.", zeroNeeds.Spoken);
        Assert.Empty(zeroNeeds.Items!);

        var emptyReviews = new ReviewList(
            Login: "joi",
            LoginPrompt: null,
            Notice: null,
            Freshness: [],
            Stale: null,
            Library: new ReviewLibraryView("empty", 0, 0, 0, "Library: 0 docs"),
            WaitingCount: 0,
            Groups: [],
            Empty: null,
            Connect: null);
        var zeroReviews = formatter.FormatReviews(emptyReviews, "work", "work laptop", multiComputer: true);
        Assert.Equal("No PRs waiting for review on work laptop.", zeroReviews.Spoken);
        Assert.Empty(zeroReviews.Items!);
    }

    private static NeedsYouRowView MakeRow(int index)
    {
        var num = index.ToString(CultureInfo.InvariantCulture);
        var ghToken = "ghp_" + new string('a', 36);
        var stripeKey = "sk_live_" + new string('b', 28);
        return new NeedsYouRowView(
            Id: $"decision:DEC-{num}",
            Kind: "decision",
            Label: "decision",
            Subject: new SubjectRefView("decision", $"DEC-{num}"),
            Item: null,
            Title: index == 1 ? $"Deploy checkout token {ghToken} now" : $"Ship milestone {num} with long title for testing truncation bounds",
            Reason: $"Bearer {stripeKey}",
            Repo: "demo/app",
            Urgency: "pulse",
            Since: KnownInstants.Epoch,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: "Decide",
            Actions: ["Decide"],
            Cli: "x",
            HighRisk: false);
    }

    private sealed class BlockingRedactor : IRedactor
    {
        public ScrubResult Scrub(string text) => new(string.Empty, [], ScrubOutcome.Blocked, BlockCode: "test-blocked");

        public bool IsSecretName(string name) => false;
    }
}
