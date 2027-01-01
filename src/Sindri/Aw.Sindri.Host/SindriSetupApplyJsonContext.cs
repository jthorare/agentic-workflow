using System.Text.Json.Serialization;

namespace Aw.Sindri.Host;

/// <summary>The local CLI report embeds HTTP setup steps. The server context has its own setup domain types.</summary>
[JsonSerializable(typeof(Commands.SetupApply.SetupApplyDocument))]
internal sealed partial class SindriSetupApplyJsonContext : JsonSerializerContext;
