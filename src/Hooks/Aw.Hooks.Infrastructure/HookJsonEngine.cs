using System.Text;
using System.Text.Json;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Ports;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Depth-bounded ('MaxDepth = 128') JSON parser and source-generated serializer backed by <see cref="HooksJsonContext"/>.
/// </summary>
internal sealed class HookJsonEngine : IHookJsonEngine
{
    private static readonly JsonDocumentOptions _docOptions = new()
    {
        MaxDepth = IHookJsonEngine.MaxJsonDepth,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    private static readonly JsonSerializerOptions _serializerOptions = AwJson.CreateOptions(HooksJsonContext.Default);

    public Result<JsonDocument> ParseObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return HooksErrors.JsonParseFailed.With("Empty JSON payload.");
        }

        try
        {
            var doc = JsonDocument.Parse(json, _docOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                return HooksErrors.JsonParseFailed.With("Hook payload must be a JSON object.");
            }

            return doc;
        }
        catch (JsonException ex)
        {
            return HooksErrors.JsonParseFailed.With(ex.Message);
        }
    }

    public JsonDocument? TryParseAny(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(text, _docOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string SerializeFailOpenLine(FailOpenLogLine line) =>
        Encoding.UTF8.GetString(AwJson.Serialize(line, _serializerOptions));

    internal static string SerializeCostLine(HookCostLogLine line) =>
        Encoding.UTF8.GetString(AwJson.Serialize(line, _serializerOptions));
}
