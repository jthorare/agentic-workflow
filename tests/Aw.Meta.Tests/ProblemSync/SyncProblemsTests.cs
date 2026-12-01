using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ports;
using Aw.Meta.Features.ProblemSync;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.ProblemSync;

// problem-sync appends problem events on edges only, one per change, and never while the retry guard's file stays the same.
public sealed class SyncProblemsTests
{
    private const string S1 = "s-one";
    private const string S2 = "s-two";
    private readonly MetaWorld _world = new();
    private readonly InMemoryRetryGuardFiles _files = new();
    private readonly InMemoryMetaEventStore _events = new();

    private SyncProblemsService Service(IKeyValueStore? values = null) => new(_files, values ?? _world.Values, new MetaEventSink(_events), _world.Clock);

    private async Task<SyncProblemsResponse> Sync(string session = S1)
    {
        var result = await Service().Handle(new SyncProblemsRequest(session), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private void Guard(string session, params GuardProblem[] problems) => _files.Put(session, GuardFiles.Json(session, problems));

    private async Task<IReadOnlyList<Core.Events.MetaEvent>> Written() =>
        (await _events.Read(0, kind: null, lane: null, 100, CancellationToken.None)).Value.Events;

    private async Task<IReadOnlyList<string>> Kinds() => [.. (await Written()).Select(static e => e.Kind)];

    private static string Field(Core.Events.MetaEvent e, string name)
    {
        using var document = JsonDocument.Parse(e.Fields);
        return document.RootElement.TryGetProperty(name, out var value) ? value.ToString() : "<absent>";
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_problem_opens_once_and_a_repeat_sync_writes_nothing()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Failures: 1, Tool: "Bash"));

        var first = await Sync();
        var second = await Sync();

        Assert.Equal(1, first.Opened);
        Assert.Equal(0, second.Opened + second.Changed + second.Escalated + second.Resolved + second.Overridden);
        var opened = Assert.Single(await Written());
        Assert.Equal("problem.opened", opened.Kind);
        Assert.Equal(S1 + "|missing-exe|rg|retry-guard/1", Field(opened, "key"));
        Assert.Equal(["missing-exe", "rg", "Bash", "1", "0", "0"], [Field(opened, "kind"), Field(opened, "resource"), Field(opened, "tool"), Field(opened, "failures"), Field(opened, "denies"), Field(opened, "advisories")]);
        Assert.Equal(S1, Field(opened, "session"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failure_count_moving_to_another_tier_writes_one_changed_and_staying_in_a_tier_writes_nothing()
    {
        Guard(S1, new GuardProblem("h1", "unknown", "abc", Failures: 1));
        _ = await Sync();

        Guard(S1, new GuardProblem("h1", "unknown", "abc", Failures: 2));
        var toTwo = await Sync();
        Guard(S1, new GuardProblem("h1", "unknown", "abc", Failures: 3));
        var toThree = await Sync();
        Guard(S1, new GuardProblem("h1", "unknown", "abc", Failures: 4));
        var toFour = await Sync();
        Guard(S1, new GuardProblem("h1", "unknown", "abc", Failures: 9));
        var toNine = await Sync();

        Assert.Equal([1, 0, 1, 0], [toTwo.Changed, toThree.Changed, toFour.Changed, toNine.Changed]);
        var changed = (await Written()).Where(static e => e.Kind == "problem.changed").ToList();
        Assert.Equal(["1", "2-3"], [Field(changed[0], "previous_tier"), Field(changed[1], "previous_tier")]);
        Assert.Equal(["2-3", "4+"], [Field(changed[0], "tier"), Field(changed[1], "tier")]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_kind_change_under_the_same_key_writes_one_changed_naming_the_old_kind()
    {
        var key = S1 + "|missing-exe|abc|retry-guard/1";
        Guard(S1, new GuardProblem("h1", "unknown", "abc", Key: key));
        _ = await Sync();

        Guard(S1, new GuardProblem("h1", "missing-exe", "abc", Key: key));
        var changed = await Sync();

        Assert.Equal(1, changed.Changed);
        var evt = (await Written()).Single(static e => e.Kind == "problem.changed");
        Assert.Equal(["missing-exe", "unknown"], [Field(evt, "kind"), Field(evt, "previous_kind")]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_first_deny_after_advisories_writes_one_escalated_and_nothing_after_that()
    {
        Guard(S1, new GuardProblem("h1", "auth-expired", "github.com", Failures: 1, Advisories: 2, Denies: 0));
        _ = await Sync();

        Guard(S1, new GuardProblem("h1", "auth-expired", "github.com", Failures: 1, Advisories: 2, Denies: 1));
        var escalated = await Sync();
        Guard(S1, new GuardProblem("h1", "auth-expired", "github.com", Failures: 1, Advisories: 2, Denies: 5));
        var again = await Sync();

        Assert.Equal([1, 0], [escalated.Escalated, again.Escalated]);
        Assert.Equal(["problem.opened", "problem.escalated"], await Kinds());
        Assert.Equal("1", Field((await Written())[1], "denies"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_deny_with_no_advisory_before_it_is_not_an_escalation()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();

        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Denies: 1));
        var denied = await Sync();

        Assert.Equal(0, denied.Escalated);
        Assert.Equal(["problem.opened"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_problem_that_disappears_resolves_once_and_a_recurrence_after_recovery_opens_again()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();

        Guard(S1);
        var resolved = await Sync();
        var quiet = await Sync();
        Guard(S1, new GuardProblem("h2", "missing-exe", "rg"));
        var recurred = await Sync();

        Assert.Equal([1, 0, 1], [resolved.Resolved, quiet.Resolved, recurred.Opened]);
        Assert.Equal(["problem.opened", "problem.resolved", "problem.opened"], await Kinds());
        Assert.Equal(["rg", "missing-exe"], [Field((await Written())[1], "resource"), Field((await Written())[1], "kind")]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Several_calls_that_share_a_key_are_one_problem_with_their_counts_added()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Failures: 1, Denies: 1), new GuardProblem("h2", "missing-exe", "rg", Failures: 2, Denies: 2, Advisories: 1));

        var first = await Sync();

        Assert.Equal(1, first.Opened);
        var opened = Assert.Single(await Written());
        Assert.Equal(["3", "3", "1"], [Field(opened, "failures"), Field(opened, "denies"), Field(opened, "advisories")]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_missing_file_resolves_whatever_the_store_held()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"), new GuardProblem("h2", "missing-path", "/no/file"));
        _ = await Sync();

        _files.Remove(S1);
        var resolved = await Sync();
        var again = await Sync();

        Assert.Equal([2, 0], [resolved.Resolved, again.Resolved]);
        Assert.Equal(2, (await Kinds()).Count(static k => k == "problem.resolved"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_never_had_a_file_writes_nothing_and_keeps_no_row()
    {
        var response = await Sync("s-none");

        Assert.Equal(0, response.Opened + response.Resolved);
        Assert.Empty(await Written());
        Assert.Null((await _world.Values.Get(KvKeys.ProblemSync("s-none"), CancellationToken.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Each_override_is_reported_once_even_when_the_file_keeps_it_for_later_syncs()
    {
        var first = new GuardOverride("h1", "2026-11-24T10:00:00Z", "polling the deploy");
        var second = new GuardOverride("h2", "2026-11-24T10:05:00Z", "need the retry", "bad-args");
        _files.Put(S1, GuardFiles.Json(S1, [], [first]));
        var one = await Sync();
        var oneAgain = await Sync();
        _files.Put(S1, GuardFiles.Json(S1, [], [first, second]));
        var two = await Sync();
        _files.Put(S1, GuardFiles.Json(S1, [], [second]));
        var rotated = await Sync();

        Assert.Equal([1, 0, 1, 0], [one.Overridden, oneAgain.Overridden, two.Overridden, rotated.Overridden]);
        var written = (await Written()).Where(static e => e.Kind == "problem.overridden").ToList();
        Assert.Equal(["h1", "polling the deploy", "2026-11-24T10:00:00Z", "unknown"], [Field(written[0], "hash"), Field(written[0], "reason"), Field(written[0], "at"), Field(written[0], "kind")]);
        Assert.Equal(["h2", "need the retry", "bad-args"], [Field(written[1], "hash"), Field(written[1], "reason"), Field(written[1], "kind")]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_hash_overridden_again_at_another_time_is_a_new_override()
    {
        _files.Put(S1, GuardFiles.Json(S1, [], [new GuardOverride("h1", "2026-11-24T10:00:00Z")]));
        _ = await Sync();

        _files.Put(S1, GuardFiles.Json(S1, [], [new GuardOverride("h1", "2026-11-24T10:00:00Z"), new GuardOverride("h1", "2026-11-24T11:00:00Z")]));
        var again = await Sync();

        Assert.Equal(1, again.Overridden);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_sessions_keep_separate_open_sets()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        Guard(S2, new GuardProblem("h9", "missing-exe", "rg"));
        _ = await Sync(S1);
        _ = await Sync(S2);

        Guard(S1);
        var one = await Sync(S1);
        var two = await Sync(S2);

        Assert.Equal([1, 0], [one.Resolved, two.Resolved]);
        var events = await Written();
        Assert.Equal(2, events.Count(static e => e.Kind == "problem.opened"));
        Assert.Equal([S1 + "|missing-exe|rg|retry-guard/1"], events.Where(static e => e.Kind == "problem.resolved").Select(static e => Field(e, "key")), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_syncs_that_read_the_same_state_at_once_write_one_event()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        var racing = new BarrierKeyValueStore(_world.Values, parties: 2);

        var results = await Task.WhenAll(
            Service(racing).Handle(new SyncProblemsRequest(S1), CancellationToken.None).AsTask(),
            Service(racing).Handle(new SyncProblemsRequest(S1), CancellationToken.None).AsTask());

        Assert.All(results, static r => Assert.True(r.IsSuccess));
        Assert.Equal(1, results.Sum(static r => r.Value.Opened));
        Assert.Equal(["problem.opened"], await Kinds());
    }

    // #4816: the loser of the claim rereads while the winner still holds its pending events in the row; it must leave them to the winner.
    [Fact, Trait("Lane", "unit")]
    public async Task A_sync_that_loses_the_claim_never_appends_the_pending_events_the_winner_is_still_flushing()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        var racing = new RereadBeforeClearKeyValueStore(_world.Values);

        var results = await Task.WhenAll(
            Service(racing).Handle(new SyncProblemsRequest(S1), CancellationToken.None).AsTask(),
            Service(racing).Handle(new SyncProblemsRequest(S1), CancellationToken.None).AsTask());

        Assert.All(results, static r => Assert.True(r.IsSuccess));
        Assert.Equal(1, results.Sum(static r => r.Value.Opened));
        Assert.Equal(["problem.opened"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_state_file_that_does_not_parse_writes_nothing_keeps_the_store_and_warns()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();
        var before = (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value;

        _files.Put(S1, "{ this is not json");
        var response = await Sync();

        Assert.NotNull(response.Warning);
        Assert.Equal(["problem.opened"], await Kinds());
        Assert.Equal(before, (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"version\":2,\"problems\":{}}")]
    [InlineData("{\"version\":\"1\",\"problems\":{}}")]
    public async Task A_state_file_with_another_version_or_shape_writes_nothing_and_warns(string text)
    {
        _files.Put(S1, text);

        var response = await Sync();

        Assert.NotNull(response.Warning);
        Assert.Empty(await Written());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"problems\":[]}")]
    [InlineData("{\"version\":1,\"problems\":null,\"overrides\":[]}")]
    public async Task A_version_1_file_with_no_problems_object_keeps_what_the_store_held_and_warns(string text)
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();
        var before = (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value;

        _files.Put(S1, text);
        var response = await Sync();

        Assert.NotNull(response.Warning);
        Assert.Equal(0, response.Resolved);
        Assert.Equal(["problem.opened"], await Kinds());
        Assert.Equal(before, (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_version_1_file_with_an_empty_problems_object_resolves_what_the_store_held()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();

        _files.Put(S1, "{\"version\":1,\"problems\":{}}");
        var response = await Sync();

        Assert.Null(response.Warning);
        Assert.Equal(1, response.Resolved);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_corrupted_store_row_is_rebuilt_from_the_file_and_the_sync_goes_on()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await _world.Values.Set(KvKeys.ProblemSync(S1), "not json at all", CancellationToken.None);

        var first = await Sync();
        var second = await Sync();

        Assert.Equal([1, 0], [first.Opened, second.Opened]);
        Assert.NotEqual("not json at all", (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Events_never_carry_error_text_and_the_new_error_fields_are_optional()
    {
        Guard(
            S1,
            new GuardProblem("h1", "unknown", "abc", PlantedErrorText: "SECRET-TOKEN-123 permission denied"),
            new GuardProblem("h2", "missing-exe", "rg", ErrorHash: "e3b0c44298fc1c149afbf4c8996fb924", DistinctErrors: 2));

        var response = await Sync();

        Assert.Equal(2, response.Opened);
        var events = await Written();
        Assert.DoesNotContain(events, static e => e.Fields.Contains("SECRET", StringComparison.Ordinal));
        Assert.Equal("<absent>", Field(events.Single(static e => Field(e, "resource") == "abc"), "distinct_errors"));
        Assert.Equal("2", Field(events.Single(static e => Field(e, "resource") == "rg"), "distinct_errors"));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    public void A_session_id_that_is_not_a_plain_id_is_refused(string session) =>
        Assert.Equal(MetaErrors.Invalid.Code, new SyncProblemsValidator().Validate(new SyncProblemsRequest(session)).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public async Task An_append_that_fails_after_the_claim_keeps_the_event_and_the_next_sync_appends_it_once()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        var failing = new FailingEventStore(_events) { Fail = true };

        var broken = await new SyncProblemsService(_files, _world.Values, new MetaEventSink(failing), _world.Clock).Handle(new SyncProblemsRequest(S1), CancellationToken.None);
        Assert.True(broken.IsError);
        Assert.Empty(await Written());
        Assert.Contains("problem.opened", (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value, StringComparison.Ordinal);

        failing.Fail = false;
        var next = await new SyncProblemsService(_files, _world.Values, new MetaEventSink(failing), _world.Clock).Handle(new SyncProblemsRequest(S1), CancellationToken.None);
        var again = await Sync();

        Assert.True(next.IsSuccess);
        Assert.Equal(["problem.opened"], await Kinds());
        Assert.Equal(0, again.Opened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_that_appends_a_pending_opened_event_reports_it()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        var failing = new FailingEventStore(_events) { Fail = true };
        _ = await new SyncProblemsService(_files, _world.Values, new MetaEventSink(failing), _world.Clock).Handle(new SyncProblemsRequest(S1), CancellationToken.None);

        failing.Fail = false;
        var retry = await new SyncProblemsService(_files, _world.Values, new MetaEventSink(failing), _world.Clock).Handle(new SyncProblemsRequest(S1), CancellationToken.None);

        Assert.True(retry.IsSuccess);
        Assert.Equal(1, retry.Value.Opened);
        Assert.Equal(["problem.opened"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_a_successful_sync_the_stored_row_has_no_pending_events()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();

        var row = ProblemMemory.Parse((await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value);

        Assert.Empty(row.Pending);
        _ = Assert.Single(row.Open);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_version_1_row_keeps_its_open_set_and_no_pending_events_and_the_next_sync_opens_nothing_again()
    {
        var key = S1 + "|missing-exe|rg|retry-guard/1";
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Key: key, Failures: 1, Tool: "Bash"));
        var v1 = "{\"v\":1,\"open\":{\"" + key + "\":{\"kind\":\"missing-exe\",\"resource\":\"rg\",\"tool\":\"Bash\",\"failures\":1,\"denies\":0,\"advisories\":0}},\"seen\":[]}";

        var parsed = ProblemMemory.Parse(v1);
        _ = await _world.Values.Set(KvKeys.ProblemSync(S1), v1, CancellationToken.None);
        var response = await Sync();

        Assert.Equal(key, Assert.Single(parsed.Open.Keys), StringComparer.Ordinal);
        Assert.Empty(parsed.Pending);
        Assert.Equal(0, response.Opened);
        Assert.Empty(await Written());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_sync_on_an_unchanged_file_appends_nothing_and_leaves_the_row_alone()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg"));
        _ = await Sync();
        var row = (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value;

        _ = await Sync();

        Assert.Equal(["problem.opened"], await Kinds());
        Assert.Equal(row, (await _world.Values.Get(KvKeys.ProblemSync(S1), CancellationToken.None)).Value);
    }

    private sealed class FailingEventStore(IMetaEventStore inner) : IMetaEventStore
    {
        public bool Fail { get; set; }

        public ValueTask<Result<long>> Append(Core.Events.MetaEvent metaEvent, CancellationToken cancellationToken) =>
            Fail ? ValueTask.FromResult(Results.Failure<long>(MetaErrors.Invalid.With("append failed"))) : inner.Append(metaEvent, cancellationToken);

        public ValueTask<Result<Core.Events.MetaEventPage>> Read(long after, string? kind, string? lane, int max, CancellationToken cancellationToken) => inner.Read(after, kind, lane, max, cancellationToken);

        public ValueTask<Result<IReadOnlyList<Core.Events.MetaEvent>>> ReadNewest(string? kind, string? lane, int max, CancellationToken cancellationToken) => inner.ReadNewest(kind, lane, max, cancellationToken);

        public ValueTask<Result<int>> Prune(DateTimeOffset olderThan, CancellationToken cancellationToken) => inner.Prune(olderThan, cancellationToken);
    }

    // Both syncs read the empty row together; then every write from the third on (the winner's clear, or the loser's second claim) waits
    // until the third read (the loser's reread) has happened, so the loser always rereads the row while the winner's pending events are in it.
    private sealed class RereadBeforeClearKeyValueStore(IKeyValueStore inner) : IKeyValueStore
    {
        private readonly TaskCompletionSource _bothRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _reread = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _reads;
        private int _writes;

        public async ValueTask<Result<string?>> Get(string key, CancellationToken cancellationToken)
        {
            var value = await inner.Get(key, cancellationToken);
            var n = Interlocked.Increment(ref _reads);
            if (n == 2)
            {
                _bothRead.SetResult();
            }
            else if (n == 3)
            {
                _reread.SetResult();
            }

            if (n <= 2)
            {
                await _bothRead.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return value;
        }

        public ValueTask<Result<Unit>> Set(string key, string value, CancellationToken cancellationToken) => inner.Set(key, value, cancellationToken);

        public async ValueTask<Result<bool>> SetIf(string key, string? expected, string value, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _writes) >= 3)
            {
                await _reread.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return await inner.SetIf(key, expected, value, cancellationToken);
        }
    }

    private sealed class BarrierKeyValueStore(IKeyValueStore inner, int parties) : IKeyValueStore
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _reads;

        public async ValueTask<Result<string?>> Get(string key, CancellationToken cancellationToken)
        {
            var value = await inner.Get(key, cancellationToken);
            var n = Interlocked.Increment(ref _reads);
            if (n == parties)
            {
                _all.SetResult();
            }

            if (n <= parties)
            {
                await _all.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return value;
        }

        public ValueTask<Result<Unit>> Set(string key, string value, CancellationToken cancellationToken) => inner.Set(key, value, cancellationToken);

        public ValueTask<Result<bool>> SetIf(string key, string? expected, string value, CancellationToken cancellationToken) => inner.SetIf(key, expected, value, cancellationToken);
    }

    private void Feed(string producer, string session, params GuardProblem[] problems) =>
        _files.PutFeed(producer, session, GuardFiles.Json(session, problems).Replace("retry-guard/1", producer + "/1", StringComparison.Ordinal));

    private static GuardProblem Context(string session, int nudges = 1) =>
        new("c1", "context-high", "main", Failures: nudges, Advisories: nudges, Key: session + "|context-high|main|context-guard/1");

    [Fact, Trait("Lane", "unit")]
    public async Task A_retry_guard_file_and_a_feed_file_of_one_session_sync_as_the_union_with_one_claim()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Failures: 1));
        Feed("context-guard", S1, Context(S1));

        var first = await Sync();
        var second = await Sync();

        Assert.Equal(2, first.Opened);
        Assert.Equal(0, second.Opened + second.Changed + second.Resolved);
        Assert.Equal(["problem.opened", "problem.opened"], await Kinds());
        Assert.Equal(S1 + "|context-high|main|context-guard/1;" + S1 + "|missing-exe|rg|retry-guard/1", string.Join(';', (await Written()).Select(static e => Field(e, "key")).Order(StringComparer.Ordinal)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_with_only_a_feed_file_syncs_and_its_problem_resolves_when_the_feed_empties()
    {
        Feed("context-guard", S1, Context(S1));
        var opened = await Sync();
        Feed("context-guard", S1);
        var resolved = await Sync();

        Assert.Equal([1, 1], [opened.Opened, resolved.Resolved]);
        Assert.Equal(["problem.opened", "problem.resolved"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_feed_file_that_does_not_parse_keeps_its_producers_keys_open_while_the_other_file_still_syncs()
    {
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Failures: 1));
        Feed("context-guard", S1, Context(S1));
        _ = await Sync();

        _files.PutFeed("context-guard", S1, "{ not json");
        Guard(S1, new GuardProblem("h1", "missing-exe", "rg", Failures: 4));
        var broken = await Sync();
        Feed("context-guard", S1, Context(S1, nudges: 1));
        var recovered = await Sync();

        Assert.Equal([0, 1, 0], [broken.Resolved, broken.Changed, recovered.Resolved + recovered.Opened]);
        Assert.NotNull(broken.Warning);
        Assert.Equal(["problem.opened", "problem.opened", "problem.changed"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_feed_file_that_cannot_be_read_keeps_its_producers_keys_open()
    {
        Feed("context-guard", S1, Context(S1));
        _ = await Sync();

        _files.PutFeed("context-guard", S1, text: null);
        _files.PutFeed("other", S1, GuardFiles.Json(S1, []).Replace("retry-guard/1", "other/1", StringComparison.Ordinal));
        var response = await Sync();

        Assert.Equal(0, response.Resolved);
        Assert.Equal(["problem.opened"], await Kinds());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_feed_file_that_does_not_parse_is_named_by_its_producer_as_a_problem_feed_file()
    {
        _files.PutFeed("context-guard", S1, "{ not json");

        var response = await Sync();

        Assert.Equal("the context-guard problem feed file is not valid JSON", response.Warning);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_retry_guard_file_that_does_not_parse_keeps_the_retry_guard_wording()
    {
        _files.Put(S1, "{ not json");

        var response = await Sync();

        Assert.Equal("the retry guard state file is not valid JSON", response.Warning);
    }

    // The same file config/lib/tests/context-guard.test.sh compares with what the real hook writes, so the hook's key format and
    // the key aw-meta opens cannot drift apart.
    [Fact, Trait("Lane", "unit")]
    public async Task The_feed_file_the_context_guard_hook_writes_opens_one_problem_with_the_hooks_key()
    {
        _files.PutFeed("context-guard", "s1", await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "ProblemSync", "Golden", "context-guard-feed.json"), TestContext.Current.CancellationToken));

        var response = await Sync("s1");

        Assert.Null(response.Warning);
        var opened = Assert.Single(await Written());
        Assert.Equal("problem.opened", opened.Kind);
        Assert.Equal("s1|context-high|main|context-guard/1", Field(opened, "key"));
    }
}
