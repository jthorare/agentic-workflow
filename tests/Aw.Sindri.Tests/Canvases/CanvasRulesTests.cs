using System.Reflection;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Canvases;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Canvases;

/// <summary>Untrusted page rules (W39, #6098): pure blocks, no scripts, no network loads, cleaned SVGs, scrubbed secrets and card-scoped writes.</summary>
[Lane(TestLane.Unit)]
public sealed class CanvasRulesTests
{
    private const string InlinePng = "data:image/png;base64,iVBORw0KGgo=";
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    [Fact]
    public void Page_from_outside_runs_nothing_and_asks_nobody()
    {
        var literal = Prepare([new CanvasBlock("text") { Text = "<script>alert(1)</script>" }]);
        Assert.True(literal.IsSuccess);
        Assert.Equal("<script>alert(1)</script>", literal.Value.Blocks[0].Text);

        var outsidePicture = Prepare([new CanvasBlock("picture") { Address = "https://evil.example/a.png", Text = "pic" }]);
        Assert.True(outsidePicture.IsError);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, outsidePicture.Error.Code);

        var fileLink = Prepare([new CanvasBlock("link") { Address = "file:///etc/passwd", Text = "secret" }]);
        Assert.True(fileLink.IsError);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, fileLink.Error.Code);
    }

    [Fact]
    public void Page_cannot_reach_Sindris_key()
    {
        PropertyInfo[] properties = [.. typeof(CanvasBlock).GetProperties(), .. typeof(CanvasPage).GetProperties()];

        Assert.DoesNotContain(properties, static p => p.PropertyType.Namespace?.StartsWith("System.Net", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(properties, static p => p.Name.Contains("Token", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Key", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Header", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Client", StringComparison.OrdinalIgnoreCase));
        Assert.True(CanvasRules.Prepare(Draft([new CanvasBlock("text") { Text = "plain" }]), new PassThroughScrubber()).IsSuccess);
    }

    [Fact]
    public void Link_shows_its_address_and_opens_only_on_a_press()
    {
        var ok = Prepare([new CanvasBlock("link") { Address = "https://status.acme.example/board", Text = "Status" }]);
        Assert.True(ok.IsSuccess);
        Assert.Equal("https://status.acme.example/board", ok.Value.Blocks[0].Address);
        Assert.Equal("Status", ok.Value.Blocks[0].Text);

        string[] blocked = ["http://acme.example", "file:///tmp/a", "javascript:alert(1)", "data:text/html,<script>x()</script>", "/relative"];
        foreach (var bad in blocked)
        {
            Assert.False(CanvasRules.IsSafeLink(bad));
            var result = Prepare([new CanvasBlock("link") { Address = bad, Text = "bad" }]);
            Assert.Equal(SindriErrors.CanvasInvalid.Code, result.Error.Code);
        }
    }

    [Fact]
    public void Agent_of_one_card_cannot_write_on_another()
    {
        var ids = new SequentialIdGenerator();
        var launch = LaunchId.From("LCH-" + new string('a', 32));
        var session = new CallerContext(CallerClass.Session, Terminal: false, "session:launch:" + launch.Value, ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null, launch);
        var owner = new CallerContext(CallerClass.Human, Terminal: false, "human:ui", ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null);
        var mate = owner with { Actor = CallerContext.MateActor, IsMate = true };
        var phone = CallerContext.Remote(DeviceId.New(ids), ids);
        var service = CallerContext.Service("workflow", ids);

        Assert.True(CanvasRules.CanWrite(session, _card, ownsCard: true).IsSuccess);
        Assert.Equal(SindriErrors.CanvasNotYourCard.Code, CanvasRules.CanWrite(session, _card, ownsCard: false).Error.Code);
        Assert.Equal(SindriErrors.CanvasNotYourCard.Code, CanvasRules.CanWrite(session, card: null, ownsCard: false).Error.Code);
        Assert.True(CanvasRules.CanWrite(owner, card: null, ownsCard: false).IsSuccess);
        Assert.True(CanvasRules.CanWrite(mate, _card, ownsCard: false).IsSuccess);
        Assert.Equal(SindriErrors.AuthRefused.Code, CanvasRules.CanWrite(phone, _card, ownsCard: true).Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, CanvasRules.CanWrite(service, _card, ownsCard: true).Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, CanvasRules.CanWrite(caller: null, _card, ownsCard: true).Error.Code);
    }

    [Theory]
    [InlineData("widget_exec")]
    [InlineData("html")]
    [InlineData("script")]
    public void Unknown_block_is_refused_with_its_name(string kind)
    {
        var result = Prepare([new CanvasBlock(kind) { Text = "x" }]);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, result.Error.Code);
        Assert.Contains(kind, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Svg_block_is_cleaned_before_it_is_stored()
    {
        const string Dirty = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" onload=\"alert(1)\">"
            + "<script>alert(1)</script><a xlink:href=\"https://evil.example/x\"><rect width=\"10\" height=\"10\" onclick=\"bad()\"/></a></svg>";

        var clean = Prepare([new CanvasBlock("svg") { Text = Dirty }]);
        Assert.True(clean.IsSuccess);
        var svg = clean.Value.Blocks[0].Text;
        Assert.Contains("<rect", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("script", svg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("evil.example", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("onload", svg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", svg, StringComparison.OrdinalIgnoreCase);

        var broken = Prepare([new CanvasBlock("svg") { Text = "<svg><rect></svg>" }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, broken.Error.Code);

        var doctype = Prepare([new CanvasBlock("svg") { Text = "<!DOCTYPE svg><svg xmlns=\"http://www.w3.org/2000/svg\"/>" }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, doctype.Error.Code);
    }

    [Fact]
    public void Chart_shows_its_numbers_as_a_table_too()
    {
        var ok = Prepare([new CanvasBlock("chart") { Format = "bar", Columns = ["Stage", "Minutes"], Rows = [["Plan", "12"], ["Build", "45.5"]] }]);
        Assert.True(ok.IsSuccess);
        Assert.Equal(["Stage", "Minutes"], ok.Value.Blocks[0].Columns);
        Assert.Equal(["Build", "45.5"], ok.Value.Blocks[0].Rows![1]);

        var badKind = Prepare([new CanvasBlock("chart") { Format = "scatter", Rows = [["A", "1"]] }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, badKind.Error.Code);

        var badNumber = Prepare([new CanvasBlock("chart") { Format = "line", Rows = [["A", "not-a-number"]] }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, badNumber.Error.Code);
    }

    [Fact]
    public void Steps_validate_boxes_and_sentences_and_scrub_text()
    {
        var ok = Prepare([new CanvasBlock("steps") { Text = "A -> B", Rows = [["box-a", "Reads the request"], ["box-b", "Stores the blob"]] }]);
        Assert.True(ok.IsSuccess);
        Assert.Equal(2, ok.Value.Blocks[0].Rows!.Count);

        var empty = Prepare([new CanvasBlock("steps") { Rows = [] }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, empty.Error.Code);
    }

    [Fact]
    public void Secret_in_a_page_is_blacked_out_before_it_is_stored()
    {
        var scrubber = new MaskingScrubber();
        var draft = Draft(
        [
            new CanvasBlock("text") { Text = "token sk-live-123 here" },
            new CanvasBlock("svg") { Text = "<svg xmlns=\"http://www.w3.org/2000/svg\"><text>sk-live-123</text></svg>" },
            new CanvasBlock("chart") { Format = "donut", Rows = [["sk-live-123", "5"]] },
        ]) with
        {
            Title = "Plan sk-live-123",
            Summary = "Summary sk-live-123",
        };

        var result = CanvasRules.Prepare(draft, scrubber);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain("sk-live-123", result.Value.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-123", result.Value.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-123", result.Value.Blocks[0].Text!, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-123", result.Value.Blocks[1].Text!, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-123", result.Value.Blocks[2].Rows![0][0], StringComparison.Ordinal);
    }

    [Fact]
    public void Canvas_read_marks_the_text_as_data_for_the_next_agent()
    {
        var ids = new SequentialIdGenerator();
        var session = new CallerContext(CallerClass.Session, Terminal: false, "session:mcp", ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null);
        var owner = new CallerContext(CallerClass.Human, Terminal: false, "human:ui", ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null);
        var mate = owner with { Actor = CallerContext.MateActor, IsMate = true };
        var phone = CallerContext.Remote(DeviceId.New(ids), ids);

        Assert.True(CanvasRules.NeedsFence(session));
        Assert.True(CanvasRules.NeedsFence(mate));
        Assert.False(CanvasRules.NeedsFence(owner));
        Assert.False(CanvasRules.NeedsFence(phone));
        Assert.True(CanvasRules.NeedsFence(CallerContext.Service("workflow", ids)));
        Assert.True(CanvasRules.NeedsFence(caller: null));
    }

    [Fact]
    public void Pages_that_differ_only_in_where_a_word_stands_have_different_hashes()
    {
        var column = Prepare([new CanvasBlock("table") { Columns = ["a"] }]);
        var row = Prepare([new CanvasBlock("table") { Rows = [["a"]] }]);
        var noText = Prepare([new CanvasBlock("text")]);
        var emptyText = Prepare([new CanvasBlock("text") { Text = string.Empty }]);

        Assert.NotEqual(column.Value.ContentHash, row.Value.ContentHash, StringComparer.Ordinal);
        Assert.NotEqual(noText.Value.ContentHash, emptyText.Value.ContentHash, StringComparer.Ordinal);
    }

    [Fact]
    public void Page_over_40_blocks_or_one_megabyte_is_refused()
    {
        CanvasBlock[] forty = [.. Enumerable.Range(0, CanvasRules.MaxBlocks).Select(static _ => new CanvasBlock("text") { Text = "ok" })];
        Assert.True(Prepare(forty).IsSuccess);

        CanvasBlock[] fortyOne = [.. Enumerable.Range(0, CanvasRules.MaxBlocks + 1).Select(static _ => new CanvasBlock("text") { Text = "ok" })];
        Assert.Equal(SindriErrors.CanvasInvalid.Code, Prepare(fortyOne).Error.Code);

        var oversized = Prepare([new CanvasBlock("text") { Text = new string('x', CanvasRules.MaxBytes + 1) }]);
        Assert.Equal(SindriErrors.CanvasInvalid.Code, oversized.Error.Code);
    }

    [Fact]
    public void External_link_and_inline_picture_follow_strict_allowlists()
    {
        var ok = CanvasRules.Prepare(Draft([new CanvasBlock("picture") { Address = InlinePng, Text = "shot" }]) with { ExternalLink = "https://dash.acme.example/1" }, new PassThroughScrubber());
        Assert.True(ok.IsSuccess);
        Assert.Equal("https://dash.acme.example/1", ok.Value.ExternalLink);

        var badLink = CanvasRules.Prepare(Draft([]) with { ExternalLink = "http://dash.acme.example/1" }, new PassThroughScrubber());
        Assert.Equal(SindriErrors.CanvasInvalid.Code, badLink.Error.Code);

        Assert.False(CanvasRules.IsSafePicture("data:image/svg+xml;base64,PHN2Zz48L3N2Zz4="));
        Assert.True(CanvasRules.IsSafePicture(InlinePng));
    }

    private static Result<CanvasPage> Prepare(IReadOnlyList<CanvasBlock> blocks) =>
        CanvasRules.Prepare(Draft(blocks), new PassThroughScrubber());

    private static CanvasPage Draft(IReadOnlyList<CanvasBlock> blocks) =>
        new(CanvasId.New(new SequentialIdGenerator()), _board, "Migration plan", Version: 1, string.Empty)
        {
            Card = _card,
            Summary = "One line summary",
            UpdatedAt = KnownInstants.Epoch,
            Blocks = blocks,
        };

    private sealed class MaskingScrubber : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("sk-live-123", "[REDACTED]", StringComparison.Ordinal);
    }
}
