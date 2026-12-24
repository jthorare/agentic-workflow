using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;

namespace Aw.Sindri.Infrastructure.Profile;

/// <summary>Adapter exposing <see cref="YamlToJson"/> behind <see cref="IYamlToJson"/> so Host never references Infrastructure directly.</summary>
internal sealed class YamlToJsonConverter : IYamlToJson
{
    public Result<string> Convert(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var problem = YamlToJson.TryConvert(yaml, out var bytes);
        return problem is not null
            ? SindriErrors.GraphInvalid.With($"YAML workflow could not be parsed: {problem}")
            : Encoding.UTF8.GetString(bytes);
    }
}
