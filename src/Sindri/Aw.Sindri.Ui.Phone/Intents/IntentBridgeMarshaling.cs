using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Platform-neutral C ABI marshaling boundary for headless intents. Enforces the 64 KB UTF-8 JSON payload cap and traps every managed exception into a
/// structured JSON error envelope so no exception can unwind across Swift / Mono AOT.
/// </summary>
public static class IntentBridgeMarshaling
{
    /// <summary>Maximum UTF-8 byte length accepted for a request or returned for a response across the C ABI boundary.</summary>
    public const int MaxPayloadBytes = 64 * 1024;

    /// <summary>Gets the shared <see cref="AwJson"/> options backed by <see cref="IntentJsonContext"/>.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = AwJson.CreateOptions(IntentJsonContext.Default);

    /// <summary>Validates length bounds and decodes a UTF-8 JSON <see cref="IntentRequest"/>.</summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded request, or an error.</returns>
    public static Result<IntentRequest> DecodeRequest(ReadOnlySpan<byte> utf8Payload)
    {
        if (utf8Payload.IsEmpty)
        {
            return new Error("INTENT-PAYLOAD-EMPTY", ErrorKind.Invalid, "Intent request payload is empty.");
        }

        if (utf8Payload.Length > MaxPayloadBytes)
        {
            return new Error("INTENT-PAYLOAD-TOO-LARGE", ErrorKind.Invalid, $"Intent request payload exceeds the {MaxPayloadBytes} byte limit.");
        }

        var parsed = AwJson.Deserialize<IntentRequest>(utf8Payload, JsonOptions);
        if (parsed.IsError)
        {
            return new Error("INTENT-INVALID-JSON", ErrorKind.Invalid, parsed.Error.Message);
        }

        return string.IsNullOrWhiteSpace(parsed.Value.Intent)
            ? new Error("INTENT-INVALID-REQUEST", ErrorKind.Invalid, "Intent name is required.")
            : parsed.Value;
    }

    /// <summary>Decodes a UTF-8 JSON <see cref="IntentResponse"/> within the 64 KB cap.</summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded response, or an error.</returns>
    public static Result<IntentResponse> DecodeResponse(ReadOnlySpan<byte> utf8Payload)
    {
        if (utf8Payload.IsEmpty)
        {
            return new Error("INTENT-PAYLOAD-EMPTY", ErrorKind.Invalid, "Intent response payload is empty.");
        }

        if (utf8Payload.Length > MaxPayloadBytes)
        {
            return new Error("INTENT-PAYLOAD-TOO-LARGE", ErrorKind.Invalid, $"Intent response payload exceeds the {MaxPayloadBytes} byte limit.");
        }

        var parsed = AwJson.Deserialize<IntentResponse>(utf8Payload, JsonOptions);
        return parsed.IsError ? new Error("INTENT-INVALID-JSON", ErrorKind.Invalid, parsed.Error.Message) : parsed.Value;
    }

    /// <summary>Serializes an <see cref="IntentResponse"/> to UTF-8 JSON guaranteed to stay within <see cref="MaxPayloadBytes"/>.</summary>
    /// <param name="response">The response to encode.</param>
    /// <returns>The UTF-8 JSON bytes.</returns>
    public static byte[] EncodeResponse(IntentResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var encoded = AwJson.Serialize(response, JsonOptions);
        if (encoded.Length <= MaxPayloadBytes)
        {
            return encoded;
        }

        var trimmed = response with { Items = null, Choices = null, Spoken = IntentSpokenFormatter.TruncateText(response.Spoken) };
        encoded = AwJson.Serialize(trimmed, JsonOptions);
        if (encoded.Length <= MaxPayloadBytes)
        {
            return encoded;
        }

        return AwJson.Serialize(IntentResponse.Failure("INTENT-RESPONSE-TOO-LARGE", "The response was too large to return."), JsonOptions);
    }

    /// <summary>
    /// Decodes <paramref name="utf8Payload"/>, invokes <paramref name="handler"/>, and encodes the response while trapping every managed exception into a
    /// structured UTF-8 JSON error envelope.
    /// </summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON request payload.</param>
    /// <param name="handler">The async intent handler.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>UTF-8 JSON bytes representing an <see cref="IntentResponse"/>.</returns>
    public static async Task<byte[]> InvokeAsync(
        ReadOnlyMemory<byte> utf8Payload,
        Func<IntentRequest, CancellationToken, Task<IntentResponse>> handler,
        CancellationToken cancellationToken = default)
    {
        if (handler is null)
        {
            return EncodeResponse(IntentResponse.Failure("INTENT-NO-HANDLER", "Intent handler is not registered."));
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
        catch (OperationCanceledException)
        {
            return EncodeResponse(IntentResponse.Failure("INTENT-TIMEOUT", "Sindri took too long to respond. Try again or open the app."));
        }
#pragma warning disable CA1031 // why: C ABI boundary must trap every managed exception and return a structured JSON error so nothing unwinds across Swift/Mono AOT
        catch (Exception)
        {
            return EncodeResponse(IntentResponse.Failure("INTENT-INTERNAL-ERROR", "Something went wrong handling that request."));
        }
#pragma warning restore CA1031
    }
}
