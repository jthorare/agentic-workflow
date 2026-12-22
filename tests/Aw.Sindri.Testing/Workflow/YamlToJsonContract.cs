using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>Contract every <see cref="IYamlToJson"/> honours: converts valid YAML to parseable JSON and refuses malformed or empty YAML with <c language="text">InvalidInput</c>.</summary>
public abstract class YamlToJsonContract
{
    /// <summary>Creates a fresh converter.</summary>
    /// <returns>The converter.</returns>
    protected abstract IYamlToJson Create();

    /// <summary>Valid YAML converts to valid JSON with the same fields.</summary>
    [Fact]
    public void Converts_valid_yaml_to_parseable_json()
    {
        var converter = Create();

        var converted = converter.Convert("version: 1\nname: Sample\n");

        Expect.True(converted.IsSuccess);
        using var doc = JsonDocument.Parse(converted.Value);
        Expect.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        Expect.Equal("Sample", doc.RootElement.GetProperty("name").GetString());
    }

    /// <summary>Malformed YAML fails with an error rather than throwing.</summary>
    [Fact]
    public void Malformed_yaml_returns_invalid_input_error()
    {
        var converter = Create();

        var failed = converter.Convert(":::not: [valid: yaml");

        Expect.True(failed.IsError);
        Expect.Equal(SindriErrors.GraphInvalid.Code, failed.Error.Code);
    }
}
