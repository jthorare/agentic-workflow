using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features.Answers;

namespace Aw.RemoteLink.Testing;

/// <summary>A link over fakes: one computer, its sshd, its Sindri, the phone's store and key, a recording observer, and the clock the test gives.</summary>
public sealed class LinkRig
{
    /// <summary>Makes the rig.</summary>
    /// <param name="clock">The clock every wait of the link uses.</param>
    /// <param name="deviceName">The device name the phone shows when it pairs.</param>
    /// <param name="reconnectTries">How many reconnect tries before the link is lost.</param>
    /// <param name="keepTrying">True for the phone app's link, which has no limit of tries.</param>
    public LinkRig(TimeProvider clock, string deviceName = "joi-phone", int reconnectTries = LinkRules.ReconnectTries, bool keepTrying = false)
    {
        Machine = new FakeComputer();
        Gate = new FakeStepGate();
        Transport = new FakeSshTransport(Machine, Gate);
        Http = new FakeLinkHttp(Machine, Gate);
        Secrets = new InMemoryLinkSecrets(Gate);
        Keys = new FakeLinkKeys();
        Observer = new RecordingLinkObserver(clock);
        Typed = A.Computer().Build();
        Ports = new LinkPorts(Transport, Http, Secrets, Keys, new SindriAnswerParser());
        Links = new ComputerLinks(Ports, new LinkEnvironment(Observer, clock, deviceName, reconnectTries) { KeepTrying = keepTrying, RandomInt = RandomNumberGenerator.GetInt32 });
    }

    /// <summary>Gets the fake computer.</summary>
    public FakeComputer Machine { get; }

    /// <summary>Gets the gate that holds fake calls at a step.</summary>
    public FakeStepGate Gate { get; }

    /// <summary>Gets the fake ssh transport.</summary>
    public FakeSshTransport Transport { get; }

    /// <summary>Gets the fake HTTP side.</summary>
    public FakeLinkHttp Http { get; }

    /// <summary>Gets the phone's store.</summary>
    public InMemoryLinkSecrets Secrets { get; }

    /// <summary>Gets the phone's keys.</summary>
    public FakeLinkKeys Keys { get; }

    /// <summary>Gets the observer.</summary>
    public RecordingLinkObserver Observer { get; }

    /// <summary>Gets the ports over the fakes, for a test that builds its own <see cref="ComputerLinks"/>.</summary>
    public LinkPorts Ports { get; }

    /// <summary>Gets what the person typed.</summary>
    public Computer Typed { get; }

    /// <summary>Gets the registry of links.</summary>
    public ComputerLinks Links { get; }

    /// <summary>Gets the link of the typed computer.</summary>
    public ComputerLink Link => Links.For(Typed).Value;

    /// <summary>Gets the line the phone's key makes in 'authorized_keys'.</summary>
    public string KeyLine => $"{Keys.Of(Typed.Id).Algorithm} {Keys.Of(Typed.Id).Base64} sindri-phone:{Typed.Id}";

    /// <summary>Lets the phone's key into the computer, as if the person had added it by hand.</summary>
    public void AuthorizeKey() => Machine.AuthorizedKeys = KeyLine + "\n";

    /// <summary>Pins the computer's current host key, as if the person had trusted it before.</summary>
    /// <returns>A task that completes when it is stored.</returns>
    public ValueTask PinHostKey() =>
        Secrets.Save(Typed.Id, new StoredLink(new HostKeyPin(Machine.HostKey.Type, Machine.HostKey.Sha256)), CancellationToken.None);
}
