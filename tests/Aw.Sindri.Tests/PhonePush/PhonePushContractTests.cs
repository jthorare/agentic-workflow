using Aw.Kernel.Testing;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Infrastructure.PhonePush;
using Aw.Sindri.Testing.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

[Lane(TestLane.Unit)]
public sealed class FakePhonePushContractTests : PhonePushContract
{
    protected override ValueTask<IPhonePush> Create(PushAddress gone)
    {
        var push = new FakePhonePush();
        push.Forgotten(gone);
        return ValueTask.FromResult<IPhonePush>(push);
    }
}

[Lane(TestLane.Integration)]
public sealed class ApplePushContractTests : PhonePushContract, IAsyncLifetime
{
    private readonly PushFolder _folder = new();
    private readonly HttpClient _http = new();
    private FakeApple _apple = null!;

    public async ValueTask InitializeAsync() => _apple = await FakeApple.Start();

    public async ValueTask DisposeAsync()
    {
        await _apple.DisposeAsync();
        _http.Dispose();
        _folder.Dispose();
    }

    protected override ValueTask<IPhonePush> Create(PushAddress gone)
    {
        _apple.ByAddress[gone.DeviceToken] = (410, """{"reason":"Unregistered"}""");
        return ValueTask.FromResult<IPhonePush>(new ApplePush(_folder.Keys, _folder.Refusal, _http, _apple.Hosts, new SkippingClock()));
    }
}
