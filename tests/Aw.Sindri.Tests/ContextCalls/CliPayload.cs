using Aw.Kernel.Json;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>Exercise the same JSON boundary as the CLI before checking the text rendered from a server fixture.</summary>
internal static class CliPayload<TContract>
{
    internal static TContract Read<TServer>(TServer value)
    {
        var options = SindriJson.CreateOptions();
        var read = AwJson.Deserialize<TContract>(AwJson.Serialize(value, options), options);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        return read.Value;
    }
}
