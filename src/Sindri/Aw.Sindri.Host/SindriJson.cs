using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Host;

/// <summary>
/// The one place that lists the package's source-generated JSON contexts (spec §4b.3, issue 5664). There is one class per
/// area because the generator refuses [JsonSerializable] in two files of one class. A new type goes in the context of its
/// area; SindriJsonContext is closed for new rows.
/// </summary>
internal static class SindriJson
{
    /// <summary>Every context, in the order their types are looked up.</summary>
    public static IReadOnlyList<JsonSerializerContext> Contexts { get; } =
        [SindriJsonContext.Default, SindriEngineJsonContext.Default, SindriBoardsJsonContext.Default, SindriRemoteJsonContext.Default,
            SindriSetupApplyJsonContext.Default];

    /// <summary>The server serializers followed by the shared HTTP bodies used by the endpoint binders.</summary>
    public static IReadOnlyList<IJsonTypeInfoResolver> Resolvers { get; } = [.. Contexts, SindriContractsJson.Resolver];

    /// <summary>All the contexts as one resolver.</summary>
    public static IJsonTypeInfoResolver Resolver { get; } = JsonTypeInfoResolver.Combine([.. Resolvers]);

    /// <summary>The Kernel JSON profile (AwJson) over every context.</summary>
    /// <param name="indented">Two-space indentation with '\n' line breaks.</param>
    /// <returns>New read-only options.</returns>
    public static JsonSerializerOptions CreateOptions(bool indented = false) => AwJson.CreateOptions(Resolver, indented);
}
