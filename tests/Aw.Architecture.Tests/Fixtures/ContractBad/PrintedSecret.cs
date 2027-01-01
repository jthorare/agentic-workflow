namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: the compiler's ToString prints the token.
internal sealed record PrintedSecret(string DeviceToken);
