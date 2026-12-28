using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>The JSON the phone sends about notifications.</summary>
[JsonSerializable(typeof(PushAddressAsk))]
internal sealed partial class PushJsonContext : JsonSerializerContext;
