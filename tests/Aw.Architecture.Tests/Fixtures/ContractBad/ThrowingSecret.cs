namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: a ToString that reads into the secret, so it fails without one.
internal sealed record ThrowingSecret(Uri TokenUrl)
{
    public override string ToString() => TokenUrl.AbsoluteUri;
}
