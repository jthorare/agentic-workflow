namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: a ToString written by hand that prints a secret which is no string.
internal sealed record PrintedUriSecret(Uri TokenUrl)
{
    public override string ToString() => $"PrintedUriSecret({TokenUrl})";
}
