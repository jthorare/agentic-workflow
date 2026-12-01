using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.GetConversationMessages;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Features.GetMessageThread;
using Aw.Sindri.Features.ListConversations;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Features.SearchMessages;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri messages status|doctor|list|conversations|thread|show|search' (messages spec §8.4, M1f): the text, --json, the refusals and the exit codes, against canned routes.</summary>
public sealed class CliMessagesVerbsTests : IDisposable
{
    internal const string Harbor = "C0HARBOR";
    internal const string Root = "1767771000.000100";
    internal const string Reply = "1767771500.000100";
    internal const string Lunch = "1767772000.000100";
    internal const string Key = "slack:thread:T0HARBOR/C0HARBOR/1767771000.000100";

    private static readonly FakeControlPlaneProbe _up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    internal static ThreadRow Row => new(Key, ConversationKind.Channel, Harbor, new MessageTs(Reply))
    {
        Thread = new MessageTs(Root),
        Class = MessageClass.DirectQuestion,
        NewestText = "can you ‮check\u0007 the fare?\nthanks",
    };

    internal static MessageLine AdaRoot => new(new MessageTs(Root), "U0ADA", "review the ‮fare\u0007 table?")
    {
        AuthorName = "Ada⁧",
        Replies = 1,
    };

    internal static MessageLine KimReply => new(new MessageTs(Reply), "U0KIM", "can you check?\nline two")
    {
        AuthorName = "Kim",
        Thread = new MessageTs(Root),
    };

    internal static string Body<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    internal static MessagesVerbs Verbs(RoutedApi api, IHumanTokenStore tokens, (StringWriter Out, StringWriter Error) io, FakeControlPlaneProbe? probe = null, IReadOnlyList<DoctorCheck>? rows = null) =>
        new(new ControlPlaneClient(probe ?? _up, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), tokens, _ => ValueTask.FromResult((RepoName?)null)), handler: api),
            new Output(io.Out, io.Error, SliceHarness.Json), _ => new ValueTask<IReadOnlyList<DoctorCheck>>(rows ?? []));

    private MessagesVerbs Owner(RoutedApi api, FakeControlPlaneProbe? probe = null, IReadOnlyList<DoctorCheck>? rows = null) =>
        Verbs(api, InMemoryHumanTokenStore.WithToken(), (_out, _error), probe, rows);

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_status_prints_the_state_path_last_read_gaps_and_scopes()
    {
        var status = new GetMessagesStatusResponse("poll", "Live (polling every 30 s)", new DateTimeOffset(2026, 11, 8, 9, 30, 0, TimeSpan.Zero), 2, ["channels:history"], RateLimit: null);
        var api = new RoutedApi().On("/sindri/messages/status", HttpStatusCode.OK, status);

        var code = await Owner(api).Run(["status"], Token);

        Assert.Equal((0, "/sindri/messages/status"), (code, Assert.Single(api.Calls).Path));
        Assert.Equal("messages: Live (polling every 30 s)\npath poll, last read 2026-11-08 09:30:00Z, 2 gaps\nscopes: channels:history\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_doctor_prints_only_the_rows_it_runs_and_exits_by_the_worst_one()
    {
        DoctorCheck[] rows = [new("messages:token", CheckState.Ok, "stored in the keychain", Fix: null), new("messages:sync", CheckState.Warn, "Offline: last read 09:41", "sindri services run messages-sync")];
        var api = new RoutedApi();

        var code = await Owner(api, new FakeControlPlaneProbe(), rows).Run(["doctor"], Token);

        Assert.Equal((1, 0), (code, api.Calls.Count));   // runs in process: no call, and Sindri may be down
        Assert.Equal("ok    messages:token    stored in the keychain\nwarn  messages:sync     Offline: last read 09:41 (fix: sindri services run messages-sync)\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_doctor_json_is_the_doctor_report_of_its_rows()
    {
        DoctorCheck[] rows = [new("messages:store", CheckState.Fail, "messages.db can't be opened", Fix: null)];

        var code = await Owner(new RoutedApi(), rows: rows).Run(["doctor", "--json"], Token);

        Assert.Equal(2, code);
        var report = JsonNode.Parse(Out)!;
        Assert.Equal(("messages:store", 2), (report["checks"]![0]!["name"]!.GetValue<string>(), report["exitCode"]!.GetValue<int>()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_list_prints_a_line_per_row_with_the_text_shown_on_one_line_and_sends_max_as_the_limit()
    {
        var api = new RoutedApi().On("/sindri/messages/lists/needs-reply", HttpStatusCode.OK, new ListMessageRowsResponse(MessageList.NeedsReply, [Row], Count: 3, Next: Key));

        var code = await Owner(api).Run(["list", "needs-reply", "--max", "1"], Token);

        Assert.Equal((0, "?limit=1"), (code, Assert.Single(api.Calls).Query));
        Assert.Equal($"needs-reply: 1 of 3 rows\n  {Key}  channel  question  newest {Reply}  can you check the fare? thanks\nmore rows: pass a bigger --max\n", Out);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("list", "inbox")]
    [InlineData("list", "unread", "--max", "0")]
    [InlineData("list", "unread", "--max", "ten")]
    [InlineData("list")]
    [InlineData("thread", Harbor, "yesterday")]
    [InlineData("show", Harbor, "--thread", Root, "--before", Lunch)]
    [InlineData("show", Harbor, "--before", "1767")]
    [InlineData("search")]
    [InlineData("status", "--watch")]
    [InlineData("send", Harbor)]
    public async Task A_bad_argument_is_refused_with_the_usage_and_calls_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Owner(api).Run(args, Token);

        Assert.Equal((2, 0), (code, api.Calls.Count));
        Assert.StartsWith("SND-CLI-003 ", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("usage: sindri messages ", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_conversations_prints_kind_name_star_and_unread_with_the_name_shown()
    {
        var rows = new ListConversationsResponse([new ConversationListRow("D0SAM", ConversationKind.Dm, "Sam‮", Starred: true, Unread: 2), new ConversationListRow(Harbor, ConversationKind.Channel, "harbor", Starred: false, Unread: 0)]);
        var api = new RoutedApi().On("/sindri/messages/conversations", HttpStatusCode.OK, rows);

        var code = await Owner(api).Run(["conversations"], Token);

        Assert.Equal(0, code);
        Assert.Equal($"  D0SAM  dm  Sam  starred  2 unread\n  {Harbor}  channel  harbor  0 unread\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_thread_prints_the_root_the_replies_and_the_row_with_names_and_indented_text()
    {
        var api = new RoutedApi().On($"/sindri/messages/threads/{Harbor}/{Root}", HttpStatusCode.OK, new GetMessageThreadResponse(AdaRoot, [KimReply], Row));

        var code = await Owner(api).Run(["thread", Harbor, Root], Token);

        Assert.Equal(0, code);
        Assert.Equal(
            $"thread {Harbor} {Root}: the root and 1 reply\n  {Root}  Ada (U0ADA)  1 reply\n      review the fare table?\n  {Reply}  Kim (U0KIM)\n      can you check?\n      line two\nrow {Key}  question\n",
            Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_show_prints_the_window_with_each_gap_before_the_line_it_ends_at_and_passes_before()
    {
        var lunch = new MessageLine(new MessageTs(Lunch), "U0LEE", "lunch?") { AuthorName = "Lee" };
        var window = new GetConversationMessagesResponse(Harbor, [AdaRoot, lunch], [new GapMarker(Harbor, new MessageTs(Root), new MessageTs(Lunch), 12)]);
        var api = new RoutedApi().On($"/sindri/messages/conversations/{Harbor}/messages", HttpStatusCode.OK, window);

        var code = await Owner(api).Run(["show", Harbor, "--before", "1767779000.000100"], Token);

        Assert.Equal((0, "?before=1767779000.000100"), (code, Assert.Single(api.Calls).Query));
        Assert.Equal(
            $"{Harbor}: 2 lines\n  {Root}  Ada (U0ADA)  1 reply\n      review the fare table?\n  12 older messages not loaded. Load older (1 per minute)\n  {Lunch}  Lee (U0LEE)\n      lunch?\n",
            Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_show_with_a_thread_reads_the_thread_route()
    {
        var api = new RoutedApi().On($"/sindri/messages/threads/{Harbor}/{Root}", HttpStatusCode.OK, new GetMessageThreadResponse(AdaRoot, [], Row: null));

        var code = await Owner(api).Run(["show", Harbor, "--thread", Root], Token);

        Assert.Equal((0, $"/sindri/messages/threads/{Harbor}/{Root}"), (code, Assert.Single(api.Calls).Path));
        Assert.StartsWith($"thread {Harbor} {Root}: the root and 0 replies\n", Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Messages_search_sends_the_words_escaped_and_prints_each_hit_with_its_conversation()
    {
        var hit = new MessageLine(new MessageTs(Root), "U0ADA", "the fare table") { Conversation = Harbor, AuthorName = "Ada" };
        var api = new RoutedApi().On("/sindri/messages/search", HttpStatusCode.OK, new SearchMessagesResponse([hit], Limited: false));

        var code = await Owner(api).Run(["search", "fare", "table", "--scope", "local"], Token);

        Assert.Equal((0, "?q=fare%20table&scope=local"), (code, Assert.Single(api.Calls).Query));
        Assert.Equal($"search 'fare table': 1 hit\n  {Harbor} {Root}  Ada (U0ADA)\n      the fare table\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_route_refusal_prints_its_code_and_exits_2()
    {
        var api = new RoutedApi().OnRaw("/sindri/messages/search", HttpStatusCode.BadRequest,
            """{"type":"about:blank","title":"SND-API-013","status":400,"detail":"only the local scope is searched until Release 3 (scope=local)"}""");

        var code = await Owner(api).Run(["search", "fare", "--scope", "slack"], Token);

        Assert.Equal(2, code);
        Assert.StartsWith("SND-API-013 ", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_reads_exit_1_when_serve_is_down_and_call_nothing()
    {
        var api = new RoutedApi();
        string[][] reads = [["status"], ["list", "unread"], ["conversations"], ["thread", Harbor, Root], ["show", Harbor], ["search", "fare"]];

        var codes = new int[reads.Length];
        for (var i = 0; i < reads.Length; i++)
        {
            codes[i] = await Owner(api, new FakeControlPlaneProbe()).Run(reads[i], Token);
        }

        Assert.Equal([1, 1, 1, 1, 1, 1], codes);
        Assert.Empty(api.Calls);
        Assert.StartsWith("SND-API-001 ", _error.ToString(), StringComparison.Ordinal);
    }
}
