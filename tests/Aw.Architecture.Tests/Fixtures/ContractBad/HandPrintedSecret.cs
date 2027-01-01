namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: a ToString written by hand that still prints the code.
internal sealed record HandPrintedSecret(string PairCode)
{
    public override string ToString() => "code " + PairCode;
}
