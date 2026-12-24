using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards.Definitions;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BoardDefinition))]
internal sealed partial class BoardDefinitionJsonContext : JsonSerializerContext;
