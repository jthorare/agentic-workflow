namespace Aw.Architecture.Tests.Fixtures.ContractGood;

// ARCH-CONTRACT-001 green: the secret is hidden.
internal sealed record HiddenSecret(string DeviceToken)
{
    public override string ToString() => "HiddenSecret(hidden)";
}
