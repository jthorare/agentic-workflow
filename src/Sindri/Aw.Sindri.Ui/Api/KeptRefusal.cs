using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Ui.Api;

/// <summary>
/// The member <c language="text">kept</c> of a refusal (issue 6030): whether Sindri holds the message of the refused call under its request id. It rides on the
/// error as an extension, so a caller can tell "nothing was taken" from "it waits" without reading the sentence.
/// </summary>
internal static class KeptRefusal
{
    private const string Name = "kept";

    /// <summary>The error with the body's <c language="text">kept</c> attached, when the body has one.</summary>
    /// <param name="error">The refusal read from the body.</param>
    /// <param name="body">The ProblemDetails body.</param>
    /// <returns>The error, extended, or as it was.</returns>
    internal static Error Extend(Error error, byte[] body)
    {
        if (Of(error) is not null || body.AsSpan().IndexOf("\"kept\""u8) < 0)
        {
            return error;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(Name, out var kept) && kept.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? error.WithExtension(Name, kept.Clone())
                : error;
        }
        catch (JsonException)
        {
            // why: a body that does not parse says nothing about the message; the code and detail were already read from it
            return error;
        }
    }

    /// <summary>What a refusal says about the message.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>True when Sindri holds it, false when it never took it, null when the refusal doesn't say.</returns>
    internal static bool? Of(Error error)
    {
        var kind = (error.Extensions ?? ErrorExtensions.Empty).FirstOrDefault(static m => string.Equals(m.Key, Name, StringComparison.Ordinal)).Value.ValueKind;
        return kind == JsonValueKind.True ? true : kind == JsonValueKind.False ? false : null;
    }
}
