using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Source-generated JSON context for headless intent requests and responses; used only through <see cref="Kernel.Json.AwJson"/>.</summary>
[JsonSerializable(typeof(IntentRequest))]
[JsonSerializable(typeof(IntentResponse))]
[JsonSerializable(typeof(IntentSnippetItem))]
internal sealed partial class IntentJsonContext : JsonSerializerContext;
