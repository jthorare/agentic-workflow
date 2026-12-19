using System.Text.Json.Serialization;

namespace Aw.RemoteLink.Features.Answers;

/// <summary>The JSON context of the two answers the computer's <c>sindri</c> command gives; used only through <c>AwJson.CreateOptions</c>.</summary>
[JsonSerializable(typeof(StatusWire))]
[JsonSerializable(typeof(PairWire))]
internal sealed partial class AnswersJsonContext : JsonSerializerContext;
