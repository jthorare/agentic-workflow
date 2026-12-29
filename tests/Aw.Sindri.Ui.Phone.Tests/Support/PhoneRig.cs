using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The phone app over the link's fakes: one computer, its sshd and its Sindri, and the phone around the app.</summary>
internal sealed class PhoneRig
{
    private readonly LinkRig _link;

    internal PhoneRig(params SavedComputer[] saved)
    {
        _link = new LinkRig(Clock);
        Store.Data = PhoneData.New with { Computers = saved };

        // Nothing waits and there is no board: the reads work, so the event stream opens.
        Waits.Decisions(Sindri, risky: false);
        Sindri.On("GET /sindri/boards", """{"boards":[]}""");
    }

    internal static Computer Studio { get; } = A.Computer().WithId("studio").WithName("studio-mac").WithHost("studio-mac.local").Build();

    internal static Computer Work { get; } = A.Computer().WithId("work").WithName("work laptop").WithHost("work-mbp.local").Build();

    internal FakeComputer Machine => _link.Machine;

    internal FakeStepGate Gate => _link.Gate;

    internal FakeSshTransport Transport => _link.Transport;

    internal FakeLinkHttp Http => _link.Http;

    internal InMemoryLinkSecrets Secrets => _link.Secrets;

    internal FakeLinkKeys Keys => _link.Keys;

    internal InMemoryPhoneStore Store { get; } = new();

    internal FakeAppLock Lock { get; } = new();

    internal FakePhoneSystem System { get; } = new();

    internal FakePhoneNotices Notices { get; } = new();

    internal MemoryClipboard Clipboard { get; } = new();

    internal FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    // why: the forward's port is made up, so no call of a test may go to whatever listens there on this box
    internal CannedSindri Sindri { get; } = new();

    internal PhoneViewModel App => field ??= new PhoneViewModel(Ports(), Tabs);

    /// <summary>Gets or sets the tabs of a connected computer; set it before the app is first asked for.</summary>
    internal IReadOnlyList<PhoneTabKind> Tabs { get; set; } = PhoneTabs.All;

    /// <summary>Gets or sets a value indicating whether the app's link has no limit of tries, as on a phone; set it before the app is first asked for.</summary>
    internal bool KeepTrying { get; set; } = true;

    private PhonePorts Ports() => new(_link.Ports, "joi-phone", Store, Lock, System, Notices, Clipboard, new SequentialIdGenerator(), Clock)
    {
        Sindri = Sindri,
        KeepTrying = KeepTrying,
    };

    internal T On<T>()
        where T : class => Assert.IsType<T>(App.Screen);

    /// <summary>Runs a flow on a UI thread, with the app already unlocked.</summary>
    internal void Run(Func<Task> flow) => UiPump.Run(async () =>
    {
        if (App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        await flow();
    });

    /// <summary>Waits for the app to get somewhere, moving the clock so the link's waits end.</summary>
    internal async Task Until(Func<bool> there, bool clock = false)
    {
        // why: on a loaded computer 4000 turns can pass in seconds with the work still queued, so both limits must be over
        var from = TimeProvider.System.GetTimestamp();
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 4000 || TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromSeconds(30), $"the app never got there: it shows {App.Screen}");

            // the fake clock moves no further than before
            if (clock && i < 4000)
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }

    internal async Task<T> Until<T>(bool clock = false)
        where T : class
    {
        await Until(() => App.Screen is T, clock);
        return On<T>();
    }

    /// <summary>The computer knows this phone: its key is there and its host key is trusted.</summary>
    internal async Task Known(Computer computer)
    {
        Machine.AuthorizedKeys = $"{Machine.AuthorizedKeys}{Keys.Of(computer.Id).Algorithm} {Keys.Of(computer.Id).Base64} sindri-phone:{computer.Id}\n";
        await Secrets.Save(computer.Id, new StoredLink(new HostKeyPin(Machine.HostKey.Type, Machine.HostKey.Sha256)), CancellationToken.None);
    }

    /// <summary>The computer knows this phone and the phone is paired with it, as after an earlier run of the app.</summary>
    internal async Task Paired(Computer computer)
    {
        await Known(computer);
        await using var earlier = new ComputerLink(computer, _link.Ports, new LinkEnvironment(_link.Observer, Clock, "joi-phone"));
        var connected = await earlier.Connect(CancellationToken.None);
        Assert.Equal(LinkPhase.Connected, connected.Value.Phase);
    }

    /// <summary>Opens the form and fills it in as a person would, with the password the fake computer takes.</summary>
    internal async Task<ComputerFormViewModel> Form()
    {
        await On<ComputersViewModel>().Add.Run();
        var form = On<ComputerFormViewModel>();
        (form.Name, form.Host, form.User) = ("studio-mac", "studio-mac.local", "joi");
        TypePassword(form);
        return form;
    }

    /// <summary>Types what the fake computer takes.</summary>
    internal void TypePassword(ComputerFormViewModel form) => form.Password = Machine.Password;

    /// <summary>Where the link of a saved computer stands.</summary>
    internal LinkPhase LinkPhaseOf(int row) => App.Session.StateOf(Store.Data.Computers[row].Computer.Id).Phase;

    /// <summary>Taps a row of the list.</summary>
    internal Task Tap(int row = 0) => On<ComputersViewModel>().Rows[row].Open.Run();

    /// <summary>Everything the app wrote or showed outside the password field.</summary>
    internal string Everything() => string.Join('\n', [.. Store.Writes, .. Secrets.Writes, .. Transport.Commands, .. Transport.SignIns, .. Http.Calls, Clipboard.Text ?? string.Empty, App.Screen.ToString() ?? string.Empty]);
}
