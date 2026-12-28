using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>The JSON the phone sends and reads about notifications.</summary>
[JsonSerializable(typeof(PushAddressAsk))]
[JsonSerializable(typeof(PushStoredWire))]
internal sealed partial class PushJsonContext : JsonSerializerContext;
