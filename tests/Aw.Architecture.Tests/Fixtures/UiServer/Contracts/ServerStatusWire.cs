namespace Aw.Architecture.Tests.Fixtures.UiServer.Contracts;

// ARCH-UI-001 green: a record of the server's wire contract, which the UI may use.
internal sealed record ServerStatusWire(bool Running);
