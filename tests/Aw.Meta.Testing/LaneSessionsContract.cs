using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The ILaneSessions contract, run against the in-memory fake and the pane-process-tree adapter.</summary>
public abstract class LaneSessionsContract
{
    private static readonly CancellationToken _none = CancellationToken.None;

    /// <summary>A fresh reader plus a way to start a Claude in a lane's pane.</summary>
    /// <returns>The reader and the starter (tmux session, how many processes below the pane's own the Claude runs, the content of its sessions record).</returns>
    protected abstract (ILaneSessions Sessions, Action<string, int, string> Start) Create();

    /// <summary>A session nothing runs in has no current id.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_with_nothing_running_has_no_current_id()
    {
        var (sessions, _) = Create();

        var found = await sessions.Current("t1-api", _none);

        Expect.That(found.IsSuccess && found.Value is null, "null");
    }

    /// <summary>The Claude may be the pane's process or any descendant of it; its record gives the id.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_id_of_a_claude_under_the_pane_is_found_at_any_depth()
    {
        var (sessions, start) = Create();
        start("t1-api", 0, "{\"sessionId\":\"s-top\"}");
        start("t1-ui", 2, "{\"pid\":1,\"sessionId\":\"s-grandchild\",\"cwd\":\"/x\"}");

        var api = await sessions.Current("t1-api", _none);
        var ui = await sessions.Current("t1-ui", _none);

        Expect.That(api.Value?.Value == "s-top", "the pane's own process");
        Expect.That(ui.Value?.Value == "s-grandchild", "a grandchild of the pane's process");
    }

    /// <summary>A record that is not JSON, has no id or an empty one answers null, not an error.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_malformed_or_empty_record_answers_null()
    {
        var (sessions, start) = Create();
        start("t1-a", 1, "{ not json");
        start("t1-b", 1, "{\"sessionId\":\"\"}");
        start("t1-c", 1, "{\"pid\":3}");
        start("t1-d", 1, "[1,2]");

        foreach (var session in new[] { "t1-a", "t1-b", "t1-c", "t1-d" })
        {
            var found = await sessions.Current(session, _none);
            Expect.That(found.IsSuccess && found.Value is null, session + " answers null");
        }
    }

    /// <summary>One read gives the id, the status and when the session started, at any depth under the pane (#5400).</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task One_read_gives_the_id_the_status_and_the_start_of_a_claude_at_any_depth()
    {
        var (sessions, start) = Create();
        start("t1-api", 0, "{\"sessionId\":\"s-top\",\"status\":\"busy\",\"startedAt\":1797000000000,\"sessionSince\":1797504566076}");
        start("t1-ui", 2, "{\"sessionId\":\"s-grandchild\",\"status\":\"idle\",\"startedAt\":1797000000000}");

        var api = await sessions.Read("t1-api", _none);
        var ui = await sessions.Read("t1-ui", _none);

        Expect.That(api.IsSuccess && string.Equals(api.Value?.Session.Value, "s-top", StringComparison.Ordinal), "the pane's own process is busy: its id");
        Expect.That(string.Equals(api.Value?.Status, "busy", StringComparison.Ordinal), "the pane's own process is busy");
        Expect.That(api.Value?.Since == DateTimeOffset.FromUnixTimeMilliseconds(1797504566076), "the session started at its last /clear");
        Expect.That(ui.IsSuccess && string.Equals(ui.Value?.Session.Value, "s-grandchild", StringComparison.Ordinal), "a grandchild is idle: its id");
        Expect.That(string.Equals(ui.Value?.Status, "idle", StringComparison.Ordinal), "a grandchild is idle");
        Expect.That(ui.Value?.Since == DateTimeOffset.FromUnixTimeMilliseconds(1797000000000), "a session never cleared started with its process");
    }

    /// <summary>A record without a usable status or time still gives its id.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_record_with_no_usable_status_or_time_is_read_without_them()
    {
        var (sessions, start) = Create();
        start("t1-a", 1, "{\"sessionId\":\"s-a\"}");
        start("t1-b", 1, "{\"sessionId\":\"s-b\",\"status\":7,\"sessionSince\":\"soon\"}");

        foreach (var session in new[] { "t1-a", "t1-b" })
        {
            var found = await sessions.Read(session, _none);
            Expect.That(found.IsSuccess && found.Value is { Status: null, Since: null }, session + " has an id and nothing else");
        }
    }

    /// <summary>No session, or a whole record with no id, is no Claude; a record that is half written is an error, so nobody takes it for a Claude that ended.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task No_claude_is_null_and_a_half_written_record_is_an_error()
    {
        var (sessions, start) = Create();
        start("t1-a", 1, "{\"pid\":3}");
        start("t1-b", 1, "{\"sessionId\":\"s-b\",\"sta");

        var nothing = await sessions.Read("t1-none", _none);
        var noId = await sessions.Read("t1-a", _none);
        var half = await sessions.Read("t1-b", _none);

        Expect.That(nothing.IsSuccess && nothing.Value is null, "no session, no Claude");
        Expect.That(noId.IsSuccess && noId.Value is null, "a record without an id is no Claude");
        Expect.That(half.IsError, "a half-written record can't be read");
    }
}
