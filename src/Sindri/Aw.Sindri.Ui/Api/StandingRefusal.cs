using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Ui.Api;

/// <summary>
/// The members <c language="text">currentText</c> and <c language="text">currentVersion</c> of SND-STANDING-001 (issue 6089): a write was made from an older text than
/// the stored one. They ride on the error as extensions, so the box can show the stored text without reading again.
/// </summary>
internal static class StandingRefusal
{
    private const string Code = "SND-STANDING-001";
    private const string Text = "currentText";
    private const string Version = "currentVersion";

    /// <summary>The error with what stands now attached, when it is this refusal and its body has both.</summary>
    /// <param name="error">The refusal read from the body.</param>
    /// <param name="body">The ProblemDetails body.</param>
    /// <returns>The error, extended, or as it was.</returns>
    internal static Error Extend(Error error, byte[] body)
    {
        if (!string.Equals(error.Code, Code, StringComparison.Ordinal))
        {
            return error;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty(Text, out var text) && text.ValueKind == JsonValueKind.String
                && document.RootElement.TryGetProperty(Version, out var version) && version.ValueKind == JsonValueKind.String
                ? error.WithExtension(Text, text.Clone()).WithExtension(Version, version.Clone())
                : error;
        }
        catch (JsonException)
        {
            // why: a body that does not parse says nothing about the text; the code and detail were already read from it
            return error;
        }
    }

    /// <summary>What the refusal says stands now.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>The stored text and its version, or null when the error is another or doesn't say.</returns>
    internal static (string Text, string Version)? Of(Error error) =>
        Member(error, Text) is { } text && Member(error, Version) is { } version ? (text, version) : null;

    private static string? Member(Error error, string name)
    {
        var value = (error.Extensions ?? ErrorExtensions.Empty).FirstOrDefault(m => string.Equals(m.Key, name, StringComparison.Ordinal)).Value;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
