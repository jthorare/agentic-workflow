#pragma warning disable MA0041, MA0150, MA0182, IDE0060 // why: the red commit holds a stub
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>Settings' Remote access card.</summary>
internal sealed class RemoteAccessViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock) : ObservableObject
{
    public bool IsAvailable => throw new NotSupportedException();

    public bool IsOn => throw new NotSupportedException();

    public string StatusLine => throw new NotSupportedException();

    public string TunnelText => throw new NotSupportedException();

    public string SleepText => throw new NotSupportedException();

    public string ErrorText => throw new NotSupportedException();

    public IReadOnlyList<RemoteDeviceItem> Devices => throw new NotSupportedException();

    public string RemoveQuestion => throw new NotSupportedException();

    internal Task Refresh(CancellationToken cancellationToken) => Task.FromException(new NotSupportedException($"{url} {api} {clock}"));

    internal Task Toggle(CancellationToken cancellationToken) => throw new NotSupportedException();

    internal void AskRemove(string device) => throw new NotSupportedException();

    internal void KeepDevice() => throw new NotSupportedException();

    internal Task Remove(CancellationToken cancellationToken) => throw new NotSupportedException();
}
