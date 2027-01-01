using System.Text.Json.Serialization;

namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: a field that a newer server adds makes the read fail.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ClosedAnswer(string? Title);
