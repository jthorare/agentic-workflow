using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Rules;

public sealed class SecretTypesTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_password_a_pair_code_and_a_credential_never_show_their_value()
    {
        var shown = new object[] { new LinkPassword("hunter2-secret"), new PairCode("ABCDE-FGHJK"), new DeviceCredential("tok-123456") }.Select(static o => o.ToString()).ToList();

        Assert.All(shown, static text => Assert.Contains("hidden", text, StringComparison.Ordinal));
        Assert.DoesNotContain(shown, static text => text!.Contains("hunter2", StringComparison.Ordinal) || text.Contains("ABCDE", StringComparison.Ordinal) || text.Contains("tok-1", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_sign_in_that_holds_a_password_does_not_print_it()
    {
        var text = SshSignIn.WithPassword(new LinkPassword("hunter2-secret")).ToString();

        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
    }
}
