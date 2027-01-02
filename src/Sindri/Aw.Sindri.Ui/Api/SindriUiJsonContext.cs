using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Ui.Api;

/// <summary>Only preferences and the local control file belong to the app.</summary>
[JsonSerializable(typeof(PreferencesFile))]
[JsonSerializable(typeof(ControlRecord))]
internal sealed partial class SindriUiJsonContext : JsonSerializerContext
{
    // Read Default after the generated partial class has initialized its static fields.
    internal static IJsonTypeInfoResolver Resolver =>
        JsonTypeInfoResolver.Combine(Default, SindriContractsJson.App);
}
