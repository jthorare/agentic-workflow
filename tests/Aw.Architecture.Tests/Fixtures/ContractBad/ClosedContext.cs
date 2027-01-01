using System.Text.Json.Serialization;

namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: the same for each type of the context.
[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(string))]
internal sealed partial class ClosedContext : JsonSerializerContext;
