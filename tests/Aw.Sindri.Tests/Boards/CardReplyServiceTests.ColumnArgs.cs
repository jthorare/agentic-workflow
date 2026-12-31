using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fixed arguments of a column's skill, and the card's spec as its value.</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("bugFixOrchestrator", ColumnSkillInput.Ticket, "--no-champion", "/bugFixOrchestrator GH-5742 --no-champion")]
    [InlineData("shipRelease", ColumnSkillInput.None, "--no-deploy --no-champion", "/shipRelease --no-deploy --no-champion")]
    [InlineData("prChampion", ColumnSkillInput.Pull, "--ready --skip-initial-review", "/prChampion 42 --ready --skip-initial-review")]
    [InlineData("review", ColumnSkillInput.None, "-q --depth=2 docs/a_b.md", "/review -q --depth=2 docs/a_b.md")]
    [InlineData("prChampion", ColumnSkillInput.Pull, null, "/prChampion 42")]
    public async Task Fixed_arguments_come_after_the_cards_value(string skill, ColumnSkillInput input, string? args, string line)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { IssueKey = "GH-5742" };

        var sent = await columns.Send(new ColumnSkill(_card, skill, input, Entry) { Args = args }, Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        Assert.StartsWith(line + " When this skill has ended", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--a\n--b")]
    [InlineData("--a; rm")]
    [InlineData("$(id)")]
    [InlineData("--a='b'")]
    public async Task Unsafe_fixed_arguments_send_nothing(string args)
    {
        var (w, _, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await columns.Send(Champion(Entry) with { Args = args }, Token);

        Assert.Equal("SND-WAKE-019", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_card_value_with_a_leading_dash_is_refused_with_fixed_arguments_too()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { IssueKey = "--force" };

        var refused = await columns.Send(new ColumnSkill(_card, "prChampion", ColumnSkillInput.Ticket, Entry) { Args = "--ready" }, Token);

        Assert.Equal("SND-WAKE-019", refused.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("spec")]
    public async Task A_path_with_no_reported_output_is_the_cards_newest_linked_spec(string? output)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        foreach (var link in new[] { "docs/specs/old.md", "docs/specs/new-design.md", "https://example.com/readme.md", "/var/tree/note.md", "../escape.md", "shots/after.png" })
        {
            card.Cards.Linked.Add(new BoardCardLinking(_card, BoardCardLinkKind.Evidence, link));
        }

        var sent = await columns.Send(new ColumnSkill(_card, "specToProvenPR", ColumnSkillInput.Path, Entry) { Output = output, Args = "--no-champion" }, Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        Assert.StartsWith("/specToProvenPR docs/specs/new-design.md --no-champion When", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../escape.md")]
    [InlineData("docs/../../escape.md")]
    [InlineData("/etc/spec.md")]
    [InlineData("-spec.md")]
    [InlineData("docs/my spec.md")]
    [InlineData("docs/$(id).md")]
    [InlineData("docs//spec.md")]
    [InlineData("https://example.com/spec.md")]
    [InlineData("docs/spec.txt")]
    public async Task A_spec_that_is_no_safe_path_in_the_repo_is_refused(string path)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var skill = new ColumnSkill(_card, "specToProvenPR", ColumnSkillInput.Path, Entry) { Output = "spec" };
        card.Cards.Linked.Add(new BoardCardLinking(_card, BoardCardLinkKind.Evidence, path));

        var linked = await columns.Send(skill, Token);
        card.Outputs["spec"] = path;
        var reported = await columns.Send(skill, Token);

        Assert.Equal(("SND-WAKE-019", "SND-WAKE-019"), (linked.Error.Code, reported.Error.Code));
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_reported_spec_wins_over_a_linked_one_and_another_output_takes_no_link()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Linked.Add(new BoardCardLinking(_card, BoardCardLinkKind.Evidence, "docs/linked.md"));
        card.Outputs["spec"] = "docs/reported.md";

        var other = await columns.Send(new ColumnSkill(_card, "prChampion", ColumnSkillInput.Path, Entry) { Output = "handoff" }, Token);
        _ = await columns.Send(new ColumnSkill(_card, "specToProvenPR", ColumnSkillInput.Path, Entry) { Output = "spec" }, Token);

        Assert.Equal("SND-WAKE-019", other.Error.Code);
        Assert.StartsWith("/specToProvenPR docs/reported.md When", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    // why: proofs are evidence links too, and one linked after the spec must not take its place
    [Fact]
    public async Task A_link_named_as_a_spec_wins_over_a_newer_document()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        foreach (var link in new[] { "docs/Specs/feature.md", "docs/proof/report.md" })
        {
            card.Cards.Linked.Add(new BoardCardLinking(_card, BoardCardLinkKind.Evidence, link));
        }

        _ = await columns.Send(new ColumnSkill(_card, "specToProvenPR", ColumnSkillInput.Path, Entry), Token);

        Assert.StartsWith("/specToProvenPR docs/Specs/feature.md When", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ColumnSkillInput.None)]
    [InlineData(ColumnSkillInput.Pull)]
    public async Task Fixed_arguments_the_redaction_would_change_send_nothing_and_the_refusal_names_the_rule(ColumnSkillInput input)
    {
        var w = await World.Start(_home.Path);
        var card = await Never.Start(w, title: "Add a button", pr: "acme/app#42");
        card.Scrubber = new HidesWord();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await card.Columns().Send(new ColumnSkill(_card, "prChampion", input, Entry) { Args = "--key=hidden" }, Token);

        Assert.Equal("SND-WAKE-019", refused.Error.Code);
        Assert.Contains("column's fixed arguments", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_waiting_line_is_typed_with_the_columns_fixed_arguments_as_the_rule_reads_now()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        Rule(card, "prChampion", ColumnSkillInput.Pull, args: "--ready --skip-initial-review");

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.StartsWith("/prChampion 42 --ready --skip-initial-review When this skill has ended", Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);
    }

    private sealed class HidesWord : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("hidden", "[redacted]", StringComparison.Ordinal);
    }
}
