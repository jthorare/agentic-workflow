using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Shared size-bounded UTF-8 JSON decoder used by both headless intent C ABI marshaling and WidgetSnapshot persistence.</summary>
internal static class BoundedJsonCodec
{
    /// <summary>Validates non-empty and <paramref name="maxBytes"/> bounds before decoding with <see cref="AwJson"/>.</summary>
    internal static Result<T> Deserialize<T>(
        ReadOnlySpan<byte> utf8Json,
        int maxBytes,
        JsonSerializerOptions options,
        BoundedJsonErrors errors)
    {
        if (utf8Json.IsEmpty)
        {
            return errors.Empty.With(errors.Empty.Title);
        }

        if (utf8Json.Length > maxBytes)
        {
            return errors.TooLarge.With(errors.TooLarge.Title);
        }

        var parsed = AwJson.Deserialize<T>(utf8Json, options);
        return parsed.IsError ? errors.Invalid.With(parsed.Error.Message) : parsed.Value;
    }
}
