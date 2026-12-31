using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Platform-neutral C ABI marshaling boundary for headless intents. Enforces the 64 KB UTF-8 JSON payload cap and traps every managed exception into a
/// structured JSON error envelope so no exception can unwind across Swift / Mono AOT.
/// </summary>
internal static class IntentBridgeMarshaling
{
    /// <summary>Maximum UTF-8 byte length accepted for a request or returned for a response across the C ABI boundary.</summary>
    internal const int MaxPayloadBytes = 64 * 1024;

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(IntentJsonContext.Default);

    /// <summary>Validates length bounds and decodes a UTF-8 JSON <see cref="IntentRequest"/>.</summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded request, or an error.</returns>
    internal static Result<IntentRequest> DecodeRequest(ReadOnlySpan<byte> utf8Payload)
    {
        var parsed = BoundedJsonCodec.Deserialize<IntentRequest>(utf8Payload, MaxPayloadBytes, _json, PhoneIntentErrors.Bounded);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        return string.IsNullOrWhiteSpace(parsed.Value.Intent)
            ? PhoneIntentErrors.InvalidRequest.With("Intent name is required.")
            : parsed.Value;
    }

    /// <summary>Decodes a UTF-8 JSON <see cref="IntentResponse"/> within the 64 KB cap.</summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded response, or an error.</returns>
    internal static Result<IntentResponse> DecodeResponse(ReadOnlySpan<byte> utf8Payload) =>
        BoundedJsonCodec.Deserialize<IntentResponse>(utf8Payload, MaxPayloadBytes, _json, PhoneIntentErrors.Bounded);

    /// <summary>Serializes an <see cref="IntentResponse"/> to UTF-8 JSON guaranteed to stay within <see cref="MaxPayloadBytes"/>.</summary>
    /// <param name="response">The response to encode.</param>
    /// <returns>The UTF-8 JSON bytes.</returns>
    internal static byte[] EncodeResponse(IntentResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var encoded = AwJson.Serialize(response, _json);
        if (encoded.Length <= MaxPayloadBytes)
        {
            return encoded;
        }

        var trimmed = response with { Items = null, Choices = null, Spoken = IntentSpokenFormatter.TruncateText(response.Spoken) };
        encoded = AwJson.Serialize(trimmed, _json);
        if (encoded.Length <= MaxPayloadBytes)
        {
            return encoded;
        }

        return AwJson.Serialize(IntentResponse.Failure(PhoneIntentErrors.ResponseTooLarge.Code, PhoneIntentErrors.ResponseTooLarge.Title), _json);
    }

    /// <summary>
    /// Decodes <paramref name="utf8Payload"/>, invokes <paramref name="handler"/>, and encodes the response while trapping every managed exception into a
    /// structured UTF-8 JSON error envelope.
    /// </summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON request payload.</param>
    /// <param name="handler">The async intent handler.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>UTF-8 JSON bytes representing an <see cref="IntentResponse"/>.</returns>
    internal static async Task<byte[]> InvokeAsync(
        ReadOnlyMemory<byte> utf8Payload,
        Func<IntentRequest, CancellationToken, Task<IntentResponse>> handler,
        CancellationToken cancellationToken = default)
    {
        if (handler is null)
        {
            return EncodeResponse(IntentResponse.Failure(PhoneIntentErrors.NoHandler.Code, PhoneIntentErrors.NoHandler.Title));
        }

        var decoded = DecodeRequest(utf8Payload.Span);
        if (decoded.IsError)
        {
            return EncodeResponse(IntentResponse.Failure(decoded.Error.Code, "I couldn't read that request."));
        }

        try
        {
            var response = await handler(decoded.Value, cancellationToken).ConfigureAwait(false);
            return EncodeResponse(response);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return EncodeResponse(IntentResponse.Failure(PhoneIntentErrors.Cancelled.Code, PhoneIntentErrors.Cancelled.Title));
        }
        catch (OperationCanceledException)
        {
            return EncodeResponse(IntentResponse.Failure(PhoneIntentErrors.Timeout.Code, "Sindri took too long to respond. Try again or open the app."));
        }
#pragma warning disable CA1031 // why: C ABI boundary must trap every managed exception and return a structured JSON error so nothing unwinds across Swift/Mono AOT
        catch (Exception)
        {
            return EncodeResponse(IntentResponse.Failure(PhoneIntentErrors.InternalError.Code, PhoneIntentErrors.InternalError.Title));
        }
#pragma warning restore CA1031
    }
}
