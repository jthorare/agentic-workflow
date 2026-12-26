namespace Aw.Sindri.Core.Attachments;

/// <summary>The extension of a kept file. Nothing else of the original name survives, so a name can't type a line into a terminal.</summary>
public static class AttachmentName
{
    /// <summary>The extension the first bytes prove, else the one of the original name when it is 1 to 8 ASCII letters or digits, else 'bin'.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="name">The original name, or null.</param>
    /// <returns>The extension, without a dot.</returns>
    public static string Extension(ReadOnlySpan<byte> bytes, string? name) => Proven(bytes) ?? Named(name);

    private static string? Proven(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => "png",
        [0xFF, 0xD8, 0xFF, ..] => "jpg",
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] => "gif",
        [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', ..] => "pdf",
        _ => bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8) ? "webp" : null,
    };

    private static string Named(string? name)
    {
        var parts = (name ?? string.Empty).Split('.');
        var own = parts.Length > 1 ? parts[^1] : string.Empty;
        return own.Length is > 0 and <= 8 && own.All(char.IsAsciiLetterOrDigit) ? own.ToLowerInvariant() : "bin";
    }
}
