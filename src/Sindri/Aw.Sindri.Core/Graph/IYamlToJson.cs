using Aw.Kernel;

namespace Aw.Sindri.Core.Graph;

/// <summary>Converts a YAML workflow document to UTF-8 JSON text for graph parsing and validation.</summary>
public interface IYamlToJson
{
    /// <summary>Converts <paramref name="yaml"/> to JSON text, or returns <see cref="SindriErrors.GraphInvalid"/> on a syntax error.</summary>
    /// <param name="yaml">The YAML document text.</param>
    /// <returns>JSON text or an error.</returns>
    public Result<string> Convert(string yaml);
}
