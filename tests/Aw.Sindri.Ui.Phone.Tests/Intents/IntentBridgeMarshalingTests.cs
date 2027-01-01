using System.Globalization;
using System.Text;
using Aw.Sindri.Ui.Phone.Intents;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Tests for <see cref="IntentBridgeMarshaling"/> covering 64 KB bounds, exception trapping, cancellation, and UTF-8 round-trips.</summary>
[Trait("Lane", "unit")]
public sealed class IntentBridgeMarshalingTests
{
    [Fact]
    public async Task IntentBridgeMarshaling_caps_payload_at_64KB_traps_all_exceptions_and_roundtrips_UTF8()
    {
        var ct = TestContext.Current.CancellationToken;
        await AssertRoundTripAsync(ct);
        await AssertInvalidInputsAsync(ct);
        await AssertTrappedExceptionsAsync(ct);
    }

    [Fact]
    public void EncodeResponse_trims_oversized_response_within_64KB()
    {
        var hugeItems = Enumerable.Range(0, 400)
            .Select(i => new IntentSnippetItem($"id-{i.ToString(CultureInfo.InvariantCulture)}", new string('x', 300), new string('y', 200)))
            .ToList();
        var encoded = IntentBridgeMarshaling.EncodeResponse(new IntentResponse(Ok: true, "Summary") { Items = hugeItems });
        Assert.True(encoded.Length <= IntentBridgeMarshaling.MaxPayloadBytes);
        var decoded = IntentBridgeMarshaling.DecodeResponse(encoded);
        Assert.True(decoded.IsSuccess);
        Assert.True(decoded.Value.Ok);
    }

    private static async Task AssertRoundTripAsync(CancellationToken ct)
    {
        var requestBytes = Encoding.UTF8.GetBytes("""{"intent":"CheckNeedsYou","computerId":"studio"}""");
        var okBytes = await IntentBridgeMarshaling.InvokeAsync(
            requestBytes,
            static (req, _) => Task.FromResult(new IntentResponse(Ok: true, $"Checked {req.ComputerId}") { ComputerId = req.ComputerId }),
            ct);
        var okDecoded = IntentBridgeMarshaling.DecodeResponse(okBytes);
        Assert.True(okDecoded.IsSuccess);
        Assert.True(okDecoded.Value.Ok);
        Assert.Equal("Checked studio", okDecoded.Value.Spoken);
        Assert.Equal("studio", okDecoded.Value.ComputerId);
    }

    private static async Task AssertInvalidInputsAsync(CancellationToken ct)
    {
        var emptyBytes = await IntentBridgeMarshaling.InvokeAsync(
            ReadOnlyMemory<byte>.Empty,
            static (_, _) => Task.FromResult(new IntentResponse(Ok: true, "never")),
            ct);
        Assert.Equal("AW-INTENT-001", IntentBridgeMarshaling.DecodeResponse(emptyBytes).Value.ErrorCode);

        var blankIntent = await IntentBridgeMarshaling.InvokeAsync(
            Encoding.UTF8.GetBytes("""{"intent":"   "}"""),
            static (_, _) => Task.FromResult(new IntentResponse(Ok: true, "never")),
            ct);
        Assert.Equal("AW-INTENT-004", IntentBridgeMarshaling.DecodeResponse(blankIntent).Value.ErrorCode);

        var badJsonBytes = await IntentBridgeMarshaling.InvokeAsync(
            Encoding.UTF8.GetBytes("{not-valid-json"),
            static (_, _) => Task.FromResult(new IntentResponse(Ok: true, "never")),
            ct);
        Assert.Equal("AW-INTENT-003", IntentBridgeMarshaling.DecodeResponse(badJsonBytes).Value.ErrorCode);

        var oversized = new byte[IntentBridgeMarshaling.MaxPayloadBytes + 1];
        Array.Fill(oversized, (byte)'a');
        var overBytes = await IntentBridgeMarshaling.InvokeAsync(
            oversized,
            static (_, _) => throw new InvalidOperationException("must not be invoked"),
            ct);
        var overDecoded = IntentBridgeMarshaling.DecodeResponse(overBytes);
        Assert.True(overDecoded.IsSuccess && !overDecoded.Value.Ok);
        Assert.Equal("AW-INTENT-002", overDecoded.Value.ErrorCode);
        Assert.Equal("AW-INTENT-001", IntentBridgeMarshaling.DecodeResponse([]).Error.Code);
        Assert.Equal("AW-INTENT-002", IntentBridgeMarshaling.DecodeResponse(oversized).Error.Code);
    }

    private static async Task AssertTrappedExceptionsAsync(CancellationToken ct)
    {
        var requestBytes = Encoding.UTF8.GetBytes("""{"intent":"CheckNeedsYou"}""");
        var syntheticToken = "ghp_" + new string('a', 36);
        var errBytes = await IntentBridgeMarshaling.InvokeAsync(
            requestBytes,
            (_, _) => throw new InvalidOperationException($"boom {syntheticToken}"),
            ct);
        var errDecoded = IntentBridgeMarshaling.DecodeResponse(errBytes);
        Assert.True(errDecoded.IsSuccess && !errDecoded.Value.Ok);
        Assert.Equal("AW-INTENT-009", errDecoded.Value.ErrorCode);
        Assert.DoesNotContain("ghp_", errDecoded.Value.Spoken, StringComparison.Ordinal);
        Assert.DoesNotContain("boom", errDecoded.Value.Spoken, StringComparison.Ordinal);

        var timeoutBytes = await IntentBridgeMarshaling.InvokeAsync(
            requestBytes,
            static (_, _) => throw new OperationCanceledException("deadline"),
            ct);
        Assert.Equal("AW-INTENT-007", IntentBridgeMarshaling.DecodeResponse(timeoutBytes).Value.ErrorCode);

        using var callerCts = new CancellationTokenSource();
        await callerCts.CancelAsync();
        var cancelBytes = await IntentBridgeMarshaling.InvokeAsync(
            requestBytes,
            static (_, token) => Task.FromCanceled<IntentResponse>(token),
            callerCts.Token);
        Assert.Equal("AW-INTENT-008", IntentBridgeMarshaling.DecodeResponse(cancelBytes).Value.ErrorCode);
    }
}
