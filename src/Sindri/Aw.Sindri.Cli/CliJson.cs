using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Cli;

/// <summary>The command line's JSON options: its own documents and the files it reads, then the wire contract. CliJsonTests proves that every type a verb reads or writes is here.</summary>
internal static class CliJson
{
    /// <summary>The contexts, in the order their types are looked up.</summary>
    internal static IJsonTypeInfoResolver Resolver { get; } = JsonTypeInfoResolver.Combine(CliJsonContext.Default, SindriContractsJson.Resolver);

    /// <summary>The Kernel JSON profile over them.</summary>
    /// <returns>New read-only options.</returns>
    internal static JsonSerializerOptions CreateOptions() => AwJson.CreateOptions(Resolver);
}
