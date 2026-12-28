using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The JSON of what the phone stores.</summary>
[JsonSerializable(typeof(Aw.Sindri.Ui.Phone.Chat.KeptChat))]
[JsonSerializable(typeof(PhoneRecord))]
[JsonSerializable(typeof(LinkRecord))]
internal sealed partial class StorageJsonContext : JsonSerializerContext;
