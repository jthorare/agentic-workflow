using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Aw.Kernel.Ids;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features;
using Aw.RemoteLink.Infrastructure;
using Aw.Sindri.Ui.Phone.Http;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Platform;
using Aw.UiDriver.Avalonia;
using Microsoft.Extensions.DependencyInjection;

// PHONE_HOST_LOG: a file that gets one line per thing the iPhone itself would have done (owner check, copy).
var log = Environment.GetEnvironmentVariable("PHONE_HOST_LOG") ?? throw new InvalidOperationException("PHONE_HOST_LOG is not set");
void Say(string line)
{
    lock (log)
    {
        File.AppendAllText(log, line + "\n");
    }
}

var memory = new Memory(Say);
var link = new ServiceCollection()
    .AddSingleton(new LinkEnvironment(new Observer(Say), TimeProvider.System, "e2e-phone"))
    .AddRemoteLinkFeatures()
    .AddSingleton<ILinkHttp>(static _ => new ForwardedHttp(TimeProvider.System))
    .AddRemoteLinkInfrastructure()
    .BuildServiceProvider();
var ports = new PhonePorts(
    new LinkPorts(link.GetRequiredService<ISshTransport>(), link.GetRequiredService<ILinkHttp>(), memory, memory, link.GetRequiredService<ISindriAnswers>()),
    "e2e-phone",
    memory,
    memory,
    memory,
    memory,
    memory,
    TimeProvider.System);

// Avalonia marks the one-view lifetime as not for apps to implement; a proxy built at run time is the way to start the phone app on a desktop.
var lifetime = DispatchProxy.Create<ISingleViewApplicationLifetime, PhoneLifetime>();
var builder = AppBuilder.Configure(() => new PhoneApp(ports)).UsePlatformDetect().WithInterFont().UseAwUiDriver([]);
builder.SetupWithLifetime(lifetime);
var window = new Window
{
    Width = 390,
    Height = 844,
    CanResize = false,
    Title = "phone",
    Content = lifetime.MainView,
    Background = new SolidColorBrush(Color.Parse("#08090a")),
    RequestedThemeVariant = ThemeVariant.Dark,
};
builder.Instance!.Run(window);

public class PhoneLifetime : DispatchProxy
{
    private object? _view;

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name == "set_MainView")
        {
            _view = args![0];
            return null;
        }

        return method?.Name == "get_MainView" ? _view : null;
    }
}

internal sealed class Observer(Action<string> say) : ILinkObserver
{
    public void Changed(ComputerId computer, LinkState state) => say($"link {state.Phase} {state.Failure}");
}

// Everything the iPhone would keep or ask: kept in memory for the life of the process.
internal sealed class Memory(Action<string> say) : ILinkSecrets, ILinkKeys, IPhoneStore, IAppLock, IPhoneSystem, IClipboard, IIdGenerator
{
    // The pictures never change the network.
    public event EventHandler? NetworkChanged
    {
        add { }
        remove { }
    }

    private readonly ConcurrentDictionary<ComputerId, StoredLink> _links = new();
    private readonly ConcurrentDictionary<ComputerId, SoftKey> _keys = new();
    private PhoneData _data = PhoneData.New;

    public bool IsAvailable => true;

    public string Name => "Face ID";

    public bool AsksForLocalNetwork => false;

    public bool HasNetwork => true;

    public void OpenSettings() => say("open-settings");

    public Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken)
    {
        say($"owner-check {method}: {reason}");
        return Task.FromResult(true);
    }

    public PhoneData Load() => _data;

    public void Save(PhoneData data) => _data = data;

    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_links.GetValueOrDefault(computer) ?? StoredLink.Empty);

    public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        _links[computer] = stored;
        say($"saved pin={stored.Pin is not null} credential={stored.Credential is not null} device={stored.Paired?.Device.Value}");
        return ValueTask.CompletedTask;
    }

    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken)
    {
        _links.TryRemove(computer, out _);
        _keys.TryRemove(computer, out _);
        return ValueTask.CompletedTask;
    }

    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IKeySigner>(_keys.GetOrAdd(computer, static _ => new SoftKey()));

    public Task<bool> SetText(string text, CancellationToken cancellationToken)
    {
        say("copied " + text);
        return Task.FromResult(true);
    }

    public Guid NewId() => Guid.NewGuid();
}

// A P-256 key that only signs, as the Secure Enclave's does.
internal sealed class SoftKey : IKeySigner
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string Algorithm => "ecdsa-sha2-nistp256";

    public ReadOnlyMemory<byte> PublicBlob
    {
        get
        {
            var q = _key.ExportParameters(false).Q;
            return (byte[])[.. Field(Encoding.ASCII.GetBytes(Algorithm)), .. Field("nistp256"u8.ToArray()), .. Field([4, .. q.X!, .. q.Y!])];
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> data) => _key.SignData(data.ToArray(), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    private static byte[] Field(byte[] bytes)
    {
        var all = new byte[4 + bytes.Length];
        BinaryPrimitives.WriteUInt32BigEndian(all, (uint)bytes.Length);
        bytes.CopyTo(all, 4);
        return all;
    }
}
