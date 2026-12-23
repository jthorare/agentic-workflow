using System.Security.Cryptography;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>A keychain that refuses the key does not throw out of a call: the call goes without it, like an unreadable token file.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientKeyReadTests
{
    [Fact]
    public async Task A_refused_key_read_ends_as_a_result()
    {
        var handler = new FakeSindriHandler(new FakeSindriApi()) { RequiredToken = "tok-1" };
        var client = new SindriApiClient(new HttpClient(handler), new Refusing(), TimeProvider.System);

        var read = await client.Ping(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);

        Assert.True(read.IsError);
    }

    private sealed class Refusing : IHumanTokenSource
    {
        public string Location => "the keychain";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => ValueTask.FromException<string?>(new CryptographicException("The keychain is locked."));
    }
}
