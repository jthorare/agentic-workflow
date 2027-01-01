using System.Text.Json.Serialization.Metadata;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Every area's JSON context as one resolver; used only through 'AwJson.CreateOptions'.</summary>
public static class SindriContractsJson
{
    /// <summary>The resolver. A new area adds its context here.</summary>
    public static IJsonTypeInfoResolver Resolver { get; } = JsonTypeInfoResolver.Combine(ErrorsJsonContext.Default);
}
