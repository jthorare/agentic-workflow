using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal static class PostHogPayloadParser
{
    private const int MaxDecompressedBytes = 4 * 1024 * 1024;

    internal static IReadOnlyList<string> ExtractEventNames(HttpRequestHead head, byte[] body)
    {
        var payload = DecodeBody(head, body);
        if (payload.Length == 0)
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            return ExtractFromRoot(doc.RootElement);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static byte[] DecodeBody(HttpRequestHead head, byte[] body)
    {
        if (body.Length == 0)
        {
            return ExtractQueryData(head.Target);
        }

        var raw = IsGzip(head) ? TryGunzip(body) : body;
        var contentType = head.FirstHeader("Content-Type") ?? string.Empty;
        return contentType.Contains("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? DecodeFormPayload(Encoding.UTF8.GetString(raw))
            : raw;
    }

    private static bool IsGzip(HttpRequestHead head) =>
        head.FirstHeader("Content-Encoding")?.Contains("gzip", StringComparison.OrdinalIgnoreCase) ?? false;

    private static byte[] TryGunzip(byte[] compressed)
    {
        try
        {
            using var input = new MemoryStream(compressed);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = gzip.Read(buffer.AsSpan())) > 0)
            {
                if (output.Length + read > MaxDecompressedBytes)
                {
                    return [];
                }

                output.Write(buffer.AsSpan(0, read));
            }

            return output.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            _ = ex;
            return [];
        }
    }

    private static byte[] ExtractQueryData(string target)
    {
        var q = target.IndexOf('?', StringComparison.Ordinal);
        return q >= 0 ? DecodeFormPayload(target[(q + 1)..]) : [];
    }

    private static byte[] DecodeFormPayload(string form)
    {
        foreach (var pair in form.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && string.Equals(pair[..eq], "data", StringComparison.Ordinal))
            {
                var value = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' ')).Trim();
                return TryDecodeBase64OrUtf8(value);
            }
        }

        return [];
    }

    private static byte[] TryDecodeBase64OrUtf8(string value)
    {
        if (value.StartsWith('{') || value.StartsWith('['))
        {
            return Encoding.UTF8.GetBytes(value);
        }

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return [];
        }
    }

    private static List<string> ExtractFromRoot(JsonElement root)
    {
        var names = new List<string>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            CollectArray(root, names);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("batch", out var batch) && batch.ValueKind == JsonValueKind.Array)
            {
                CollectArray(batch, names);
            }
            else
            {
                CollectObjectEvent(root, names);
            }
        }

        return names;
    }

    private static void CollectArray(JsonElement array, List<string> names)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                CollectObjectEvent(item, names);
            }
        }
    }

    private static void CollectObjectEvent(JsonElement obj, List<string> names)
    {
        if (obj.TryGetProperty("event", out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var name = prop.GetString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                names.Add(name);
            }
        }
    }
}
