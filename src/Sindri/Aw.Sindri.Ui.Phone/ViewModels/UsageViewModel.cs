using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The Usage tab. Not read yet.</summary>
internal sealed class UsageViewModel : ObservableObject, IPhoneTab
{
    internal UsageViewModel(ISindriApi api, Func<Uri> address)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(address);
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets who is out of usage.</summary>
    public IReadOnlyList<UsageStop> Stops { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether Sindri was read and nobody is out.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>Gets Sindri's own words for the last call that failed, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Reads who is out.</summary>
    /// <returns>The task.</returns>
    internal Task Load() => Task.CompletedTask;
}
