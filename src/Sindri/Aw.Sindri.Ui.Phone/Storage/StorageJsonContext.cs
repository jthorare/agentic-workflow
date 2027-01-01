using System.Text.Json.Serialization;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The JSON of what the phone stores.</summary>
[JsonSerializable(typeof(KeptChat))]
[JsonSerializable(typeof(KeptViews))]
[JsonSerializable(typeof(PhoneRecord))]
[JsonSerializable(typeof(LinkRecord))]
internal sealed partial class StorageJsonContext : JsonSerializerContext;
