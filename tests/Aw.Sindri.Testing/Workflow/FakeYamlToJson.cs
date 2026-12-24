using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>In-memory <see cref="IYamlToJson"/> test double accepting JSON directly or simple flat <c language="text">key: value</c> YAML lines. Passes <see cref="YamlToJsonContract"/>.</summary>
public sealed class FakeYamlToJson : IYamlToJson
{
    /// <inheritdoc />
    public Result<string> Convert(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return SindriErrors.GraphInvalid.With("empty YAML input");
        }

        var trimmed = yaml.TrimStart();
        return trimmed.StartsWith('{') || trimmed.StartsWith('[') ? ValidateJson(trimmed) : ParseFlatYaml(yaml);
    }

    private static Result<string> ValidateJson(string json)
    {
        try
        {
            _ = JsonDocument.Parse(json);
            return json;
        }
        catch (JsonException ex)
        {
            return SindriErrors.GraphInvalid.With(ex.Message);
        }
    }

    private static Result<string> ParseFlatYaml(string yaml)
    {
        var obj = new JsonObject();
        foreach (var raw in yaml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                return SindriErrors.GraphInvalid.With($"invalid YAML line '{line}'");
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            obj[key] = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var num) ? num : value.Trim('"');
        }

        return obj.Count == 0 ? SindriErrors.GraphInvalid.With("empty YAML document") : obj.ToJsonString();
    }
}
