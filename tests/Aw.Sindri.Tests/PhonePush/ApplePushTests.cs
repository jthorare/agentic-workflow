using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Infrastructure.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

[Lane(TestLane.Integration)]
public sealed class ApplePushTests : IAsyncLifetime
{
    // made up: only its shape (hexadecimal) matters
    private static readonly string _address = new('a', 64);

    private readonly PushFolder _folder = new();
    private readonly SkippingClock _clock = new();
    private readonly HttpClient _http = new();
    private FakeApple _apple = null!;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static PushAddress Phone => new(_address, PushEnvironment.Production);

    public async ValueTask InitializeAsync() => _apple = await FakeApple.Start();

    public async ValueTask DisposeAsync()
    {
        await _apple.DisposeAsync();
        _http.Dispose();
        _folder.Dispose();
    }

    private ApplePush Sender() => new(_folder.Keys, _folder.Refusal, _http, _apple.Hosts, _clock);

    private static ValueTask<PushOutcome> Send(ApplePush sender, int waiting = 1) => sender.Send(Phone, new PushNote(waiting, "tap-1"), Cancel);

    [Fact]
    public async Task A_note_goes_to_Apple_over_HTTP_2_with_the_headers_Apple_asks_for()
    {
        var outcome = await Send(Sender());

        Assert.Equal(PushResult.Sent, outcome.Result);
        var request = Assert.Single(_apple.Requests);
        Assert.Equal(("HTTP/2", "POST", "/3/device/" + _address), (request.Protocol, request.Method, request.Path));
        Assert.Equal("com.example.sindri", request.Headers["apns-topic"]);
        Assert.Equal("alert", request.Headers["apns-push-type"]);
        Assert.Equal("10", request.Headers["apns-priority"]);
        Assert.Equal("needs-you:tap-1", request.Headers["apns-collapse-id"]);
        Assert.Equal((_clock.GetUtcNow() + TimeSpan.FromHours(1)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), request.Headers["apns-expiration"]);
    }

    [Fact]
    public async Task Text_holds_only_the_count_and_the_word_a_tap_brings_back()
    {
        var sender = Sender();

        _ = await Send(sender, waiting: 5);
        _ = await Send(sender);

        Assert.Equal(
            [
                """{"aps":{"alert":{"body":"5 questions wait"},"sound":"default"},"open":"tap-1"}""",
                """{"aps":{"alert":{"body":"1 question waits"},"sound":"default"},"open":"tap-1"}""",
            ],
            _apple.Requests.Select(static r => r.Body));
    }

    [Fact]
    public async Task The_request_is_signed_with_the_owners_key()
    {
        _ = await Send(Sender());

        var parts = Assert.Single(_apple.Requests).Headers["authorization"]["bearer ".Length..].Split('.');
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(_folder.PublicPart, out _);
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Decode(parts[2]), HashAlgorithmName.SHA256));
        using var header = JsonDocument.Parse(Decode(parts[0]));
        using var claims = JsonDocument.Parse(Decode(parts[1]));
        Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("KEY1234567", header.RootElement.GetProperty("kid").GetString());
        Assert.Equal("TEAM123456", claims.RootElement.GetProperty("iss").GetString());
        Assert.Equal(_clock.GetUtcNow().ToUnixTimeSeconds(), claims.RootElement.GetProperty("iat").GetInt64());
    }

    [Theory]
    [InlineData(19, 1)]
    [InlineData(49, 1)]
    [InlineData(51, 2)]
    public async Task A_signed_note_is_used_for_50_minutes(int minutes, int different)
    {
        var sender = Sender();
        _ = await Send(sender);
        _clock.Advance(TimeSpan.FromMinutes(minutes));
        _ = await Send(sender);

        Assert.Equal(different, _apple.Requests.Select(static r => r.Headers["authorization"]).Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(19, 1, "Failed")]
    [InlineData(21, 2, "Sent")]
    public async Task An_expired_signed_note_is_made_again_only_when_it_is_20_minutes_old(int minutes, int requests, string result)
    {
        var sender = Sender();
        _ = await Send(sender);
        _apple.Requests.Clear();
        _clock.Advance(TimeSpan.FromMinutes(minutes));
        _apple.Next.Enqueue((403, """{"reason":"ExpiredProviderToken"}"""));

        var outcome = await Send(sender);

        Assert.Equal((result, requests), (outcome.Result.ToString(), _apple.Requests.Count));
    }

    [Fact]
    public async Task Apple_says_gone_and_the_caller_is_told_to_forget_the_address()
    {
        _apple.Next.Enqueue((410, """{"reason":"Unregistered","timestamp":1798459200000}"""));

        var outcome = await Send(Sender());

        Assert.Equal(new PushOutcome(PushResult.Gone, "Unregistered", DateTimeOffset.FromUnixTimeMilliseconds(1798459200000)), outcome);
        Assert.Single(_apple.Requests);
    }

    [Fact]
    public async Task A_410_deletes_the_refusal_that_was_kept_for_the_phone()
    {
        var sender = Sender();
        _apple.Next.Enqueue((403, """{"reason":"InvalidProviderToken"}"""));
        _ = await Send(sender);
        _apple.Next.Enqueue((410, """{"reason":"Unregistered"}"""));

        _ = await Send(sender);

        Assert.Empty(_folder.Refusal.Read());
    }

    [Theory]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task A_busy_Apple_is_asked_again(int status)
    {
        _apple.Next.Enqueue((status, null));

        var outcome = await Send(Sender());

        Assert.Equal((PushResult.Sent, 2), (outcome.Result, _apple.Requests.Count));
    }

    [Fact]
    public async Task It_gives_up_after_10_minutes()
    {
        for (var i = 0; i < 20; i++)
        {
            _apple.Next.Enqueue((503, """{"reason":"ServiceUnavailable"}"""));
        }

        var outcome = await Send(Sender());

        Assert.Equal((PushResult.Failed, "ServiceUnavailable"), (outcome.Result, outcome.Reason));
        Assert.Equal([5, 10, 20, 40, 80, 160, 240], _clock.Waits.Select(static w => (int)w.TotalSeconds));
        Assert.Equal(8, _apple.Requests.Count);
    }

    [Fact]
    public async Task A_refusal_is_kept_by_its_reason_until_a_note_gets_through()
    {
        var sender = Sender();
        _apple.Next.Enqueue((403, """{"reason":"InvalidProviderToken"}"""));

        var refused = await Send(sender);
        var kept = _folder.Refusal.Read();
        _ = await Send(sender);

        Assert.Equal((PushResult.Failed, "InvalidProviderToken"), (refused.Result, refused.Reason));
        Assert.Equal(["InvalidProviderToken"], kept);
        Assert.Empty(_folder.Refusal.Read());
    }

    [Fact]
    public async Task A_reason_that_is_not_a_plain_word_is_not_repeated()
    {
        _apple.Next.Enqueue((400, $$"""{"reason":"bad {{_address}}"}"""));

        var outcome = await Send(Sender());

        Assert.Equal("status-400", outcome.Reason);
    }

    [Fact]
    public async Task A_key_file_others_can_read_is_not_used()
    {
        _folder.Mode(ApplePushKeys.KeyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        var outcome = await Send(Sender());

        Assert.Equal(PushResult.Failed, outcome.Result);
        Assert.Empty(_apple.Requests);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        using var empty = new PushFolder(withKey: false);

        var outcome = await Send(new ApplePush(empty.Keys, empty.Refusal, _http, _apple.Hosts, _clock));

        Assert.Equal(PushResult.Off, outcome.Result);
        Assert.Empty(_apple.Requests);
    }

    [Fact]
    public void Without_a_key_or_with_one_others_can_read_it_cannot_send()
    {
        using var empty = new PushFolder(withKey: false);
        var without = new ApplePush(empty.Keys, empty.Refusal, _http, _apple.Hosts, _clock).CanSend();
        _folder.Mode(ApplePushKeys.KeyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        Assert.Equal((false, false), (without, Sender().CanSend()));
    }

    [Fact]
    public async Task An_address_that_is_not_hexadecimal_never_becomes_a_path()
    {
        var outcome = await Sender().Send(new PushAddress("../3/other", PushEnvironment.Production), new PushNote(1, "tap-1"), Cancel);

        Assert.Equal((PushResult.Failed, "BadDeviceToken"), (outcome.Result, outcome.Reason));
        Assert.Empty(_apple.Requests);
    }

    [Fact]
    public async Task A_sandbox_address_goes_to_the_sandbox_server()
    {
        await using var sandbox = await FakeApple.Start();
        var sender = new ApplePush(_folder.Keys, _folder.Refusal, _http, new ApplePushHosts(_apple.Address, sandbox.Address), _clock);

        _ = await sender.Send(new PushAddress(_address, PushEnvironment.Sandbox), new PushNote(1, "tap-1"), Cancel);

        Assert.Equal((0, 1), (_apple.Requests.Count, sandbox.Requests.Count));
    }

    [Fact]
    public async Task A_refusal_for_one_phone_stays_when_another_gets_through()
    {
        var sender = Sender();
        var other = new PushAddress(new string('b', 64), PushEnvironment.Production);
        _apple.Next.Enqueue((400, """{"reason":"BadTopic"}"""));

        _ = await Send(sender);
        _ = await sender.Send(other, new PushNote(1, "tap-1"), Cancel);

        Assert.Equal(["BadTopic"], _folder.Refusal.Read());
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(_folder.Folder, "*", SearchOption.AllDirectories), static p => p.Contains(_address, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_clock_set_back_does_not_keep_an_old_signed_note()
    {
        var sender = Sender();
        _ = await Send(sender);
        _clock.Skew = TimeSpan.FromHours(-3);

        _ = await Send(sender);

        Assert.Equal(2, _apple.Requests.Select(static r => r.Headers["authorization"]).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task A_clock_set_back_during_the_tries_does_not_make_them_go_on()
    {
        for (var i = 0; i < 20; i++)
        {
            _apple.Next.Enqueue((503, null));
        }

        _clock.OnWait = () => _clock.Skew -= TimeSpan.FromHours(1);

        var outcome = await Send(Sender());

        Assert.Equal((PushResult.Failed, 8), (outcome.Result, _apple.Requests.Count));
    }

    [Fact]
    public async Task A_cancel_during_a_wait_ends_the_send()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        _clock.Held = true;
        _apple.Next.Enqueue((503, null));
        var sending = Sender().Send(Phone, new PushNote(1, "tap-1"), cancel.Token).AsTask();
        await _clock.Waiting.WaitAsync(Cancel);

        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
        Assert.Single(_apple.Requests);
    }

    [Fact]
    public async Task The_reason_is_kept_while_the_tries_go_on()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        _clock.Held = true;
        _apple.Next.Enqueue((503, """{"reason":"ServiceUnavailable"}"""));
        var sending = Sender().Send(Phone, new PushNote(1, "tap-1"), cancel.Token).AsTask();
        await _clock.Waiting.WaitAsync(Cancel);

        var kept = _folder.Refusal.Read();
        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
        Assert.Equal(["ServiceUnavailable"], kept);
    }

    [Fact]
    public async Task An_unreachable_Apple_is_tried_for_10_minutes()
    {
        var closed = await FakeApple.Start();
        var hosts = closed.Hosts;
        await closed.DisposeAsync();

        var outcome = await Send(new ApplePush(_folder.Keys, _folder.Refusal, _http, hosts, _clock));

        Assert.Equal((PushResult.Failed, "Unreachable", 7), (outcome.Result, outcome.Reason, _clock.Waits.Count));
    }

    [Fact]
    public void An_address_is_never_printed() => Assert.DoesNotContain(_address, Phone.ToString(), StringComparison.Ordinal);

    private static byte[] Decode(string part) => System.Buffers.Text.Base64Url.DecodeFromChars(part);
}
