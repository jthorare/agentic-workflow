using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The keychain is read once per computer and off the UI thread, and never answers with what is no longer true.</summary>
[Trait("Lane", "unit")]
public sealed class KeptSecretsTests
{
    private static readonly ComputerId _studio = PhoneRig.Studio.Id;

    private readonly InMemoryLinkSecrets _store = new(new FakeStepGate());
    private readonly KeptSecrets _kept;
    private int _reads;

    public KeptSecretsTests()
    {
        _kept = new KeptSecrets(_store);
        _store.Reading = () => _ = Interlocked.Increment(ref _reads);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_hundred_calls_read_the_store_once()
    {
        await Pair("one");

        _ = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Value()));
        for (var i = 0; i < 50; i++)
        {
            Assert.Equal("one", await Value());
        }

        Assert.Equal(1, _reads);
    }

    [Fact]
    public void The_store_is_not_read_on_the_thread_that_asks() => UiPump.Run(async () =>
    {
        await Pair("one");
        var ui = Environment.CurrentManagedThreadId;
        var read = 0;
        _store.Reading = () => read = Environment.CurrentManagedThreadId;

        _ = await Value();

        Assert.NotEqual(0, read);
        Assert.NotEqual(ui, read);
    });

    [Fact]
    public async Task A_new_pairing_is_what_the_next_call_sends()
    {
        await Pair("one");
        _ = await Value();

        await Pair("two");

        Assert.Equal("two", await Value());
    }

    [Fact]
    public async Task A_removed_computer_has_no_credential_any_more()
    {
        await Pair("one");
        _ = await Value();

        await _kept.Remove(_studio, Ct);

        Assert.Null(await Value());
    }

    [Fact]
    public async Task A_refused_read_and_a_computer_that_is_not_paired_are_asked_again()
    {
        Assert.Null(await Value());
        _store.Refuses = true;
        _ = await Assert.ThrowsAsync<CryptographicException>(Value);
        _store.Refuses = false;
        await _store.Save(_studio, new StoredLink(Credential: new DeviceCredential("one")), Ct);   // by another user of the store

        Assert.Equal("one", await Value());
    }

    // A dial must find out that the phone refuses its key.
    [Fact]
    public async Task The_link_reads_the_store_itself()
    {
        await Pair("one");
        _ = await Value();
        _store.Refuses = true;

        _ = await Assert.ThrowsAsync<CryptographicException>(async () => await _kept.Load(_studio, Ct));
        Assert.Equal("one", await Value());
    }

    [Fact]
    public async Task Nothing_is_kept_while_the_app_is_not_open()
    {
        await Pair("one");
        _ = await Value();

        _kept.Open(open: false);
        _ = await Value();
        _ = await Value();
        Assert.Equal(3, _reads);

        _kept.Open(open: true);
        _ = await Value();
        _ = await Value();
        Assert.Equal(4, _reads);
    }

    [Fact]
    public void The_app_reads_it_again_after_a_refusal_and_after_it_left_and_not_for_each_call()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        rig.Sindri.On("GET /sindri/events", string.Empty);
        _ = rig.Sindri.Open.Add("GET /sindri/events");
        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Tap();
            var home = await rig.Until<HomeViewModel>();
            await rig.Until(() => rig.Sindri.Calls.Contains("GET /sindri/events"));
            var reads = 0;
            rig.Secrets.Reading = () => _ = Interlocked.Increment(ref reads);
            var needsYou = home.Pages.First(static p => p.Model is NeedsYouViewModel).Model;
            for (var i = 0; i < 20; i++)
            {
                await needsYou.Reload.Run();
            }

            Assert.Equal(0, reads);

            rig.Sindri.Refuses = true;
            await needsYou.Reload.Run();
            rig.Sindri.Refuses = false;
            await needsYou.Reload.Run();
            Assert.InRange(reads, 1, 2);   // the link's own probe may read it too

            await rig.App.Leave();
            await rig.App.Return();
            reads = 0;
            await needsYou.Reload.Run();
            Assert.InRange(reads, 1, 2);
        });
    }

    private async Task Pair(string credential) => await _kept.Save(_studio, new StoredLink(Credential: new DeviceCredential(credential)), Ct);

    private async Task<string?> Value() => (await _kept.Credential(_studio, Ct))?.Value;
}
