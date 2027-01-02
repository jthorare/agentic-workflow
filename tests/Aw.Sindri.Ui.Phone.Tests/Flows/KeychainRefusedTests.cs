using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The phone's keychain can refuse a read. Every place says so and offers another try, and nothing ends the app.</summary>
[Trait("Lane", "unit")]
public sealed class KeychainRefusedTests : IDisposable
{
    private const string Words = "couldn't read its key";

    private readonly CannedSindri _sindri = new();
    private readonly InMemoryLinkSecrets _secrets = new(new FakeStepGate());
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;
    private int _refused;

    public KeychainRefusedTests()
    {
        var computer = ComputerId.Create("studio").Value;
        _secrets.Save(computer, new StoredLink(Credential: new DeviceCredential("made-up")), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        _http = RemoteSindri.Watched(_sindri, () => _refused++);
        _tab = new NeedsYouViewModel(RemoteSindri.Client(_http, _secrets, computer, clock), static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        Waits.Decisions(_sindri, risky: false, "DEC-1");
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task A_read_says_it_keeps_what_was_shown_and_works_again_on_the_next_try()
    {
        await _tab.Load();
        var before = _sindri.Calls.Count;
        _secrets.Refuses = true;

        await _tab.Reload.Run();
        Assert.Contains(Words, _tab.Problem, StringComparison.Ordinal);
        _ = Assert.Single(_tab.Cards);
        Assert.Equal((before, 0), (_sindri.Calls.Count, _refused));

        _secrets.Refuses = false;
        await _tab.Reload.Run();
        Assert.Null(_tab.Problem);
    }

    [Fact]
    public async Task A_tap_says_it_and_nothing_is_sent()
    {
        await _tab.Load();
        _secrets.Refuses = true;

        await _tab.Cards[0].Choices[0].Send.Run();

        Assert.Contains(Words, _tab.Refused.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Waits.Answer("DEC-1"), _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public void Taps_on_a_saved_computer_say_it()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch));
        rig.Run(async () =>
        {
            await rig.Known(PhoneRig.Studio);
            rig.Secrets.Refuses = true;
            await rig.Tap();
            Assert.Contains(rig.On<FailureViewModel>().Lines, static l => l.Contains("keychain", StringComparison.Ordinal));

            await rig.On<FailureViewModel>().Back.Run();
            await rig.On<ComputersViewModel>().ToggleEdit.Run();
            await rig.Tap();
            await rig.On<ComputerFormViewModel>().Remove.Run();
            var remove = rig.On<RemoveComputerViewModel>();
            await remove.RemoveHereOnly.Run();
            Assert.Contains("keychain", remove.Problem, StringComparison.Ordinal);
            _ = Assert.Single(rig.Store.Data.Computers);
        });
    }

    [Fact]
    public void Asking_for_the_key_line_says_it_and_offers_another_try()
    {
        var rig = new PhoneRig();
        rig.Run(async () =>
        {
            var form = await rig.Form();
            rig.Keys.Refuses = true;
            await form.PickKey.Run();
            await form.Submit.Run();
            var failure = rig.On<FailureViewModel>();

            rig.Keys.Refuses = false;
            await failure.Buttons[0].Tap.Run();
            _ = rig.On<KeyLineViewModel>();
        });
    }
}
