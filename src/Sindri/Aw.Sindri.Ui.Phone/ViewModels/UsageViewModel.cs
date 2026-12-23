using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Usage tab: the agents out of usage and when each resets, read from Home. It only reads. Sindri holds no figure for how much is left, so the tab shows none.
/// What was read stays on the screen while the link is gone. Nothing is kept on disk.
/// </summary>
internal sealed class UsageViewModel : ObservableObject, IPhoneTab
{
    private const string Kind = "agent-limited";
    private const int MaxPages = 5;

    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private bool _read;

    internal UsageViewModel(ISindriApi api, Func<Uri> address)
    {
        (_api, _address) = (api, address);
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets who is out of usage.</summary>
    public IReadOnlyList<UsageStop> Stops { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether nothing was read yet and a read is under way.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether Sindri was read and nobody is out.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>Gets why the last read failed or was incomplete, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Reads who is out.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        IsLoading = !_read;
        var stops = new List<UsageStop>();
        string? after = null;
        for (var page = 0; page < MaxPages && (page == 0 || after is not null); page++)
        {
            var home = await _api.Home(_address(), after, CancellationToken.None).ConfigureAwait(true);
            if (home.IsError)
            {
                (IsLoading, IsEmpty, Problem) = (false, false, home.Error.Message);
                return;
            }

            if (LaneProblem(home.Value) is { } problem)
            {
                (IsLoading, IsEmpty, Problem) = (false, false, problem);
                return;
            }

            stops.AddRange(home.Value.NeedsYou.Concat(home.Value.Moving)
                .Where(static r => string.Equals(r.Kind, Kind, StringComparison.Ordinal))
                .Select(static r => new UsageStop(r.Title)));
            after = home.Value.Cursor;
        }

        _read = true;
        Stops = stops;
        Problem = after is null ? null : "Only the first five pages of Home were checked. More agents may be out of usage.";
        IsEmpty = stops.Count == 0 && Problem is null;
        IsLoading = false;
    }

    private static string? LaneProblem(HomeView home)
    {
        var lanes = home.Sources?.FirstOrDefault(static source => string.Equals(source.Name, "home-lanes", StringComparison.Ordinal));
        return lanes is not null && (string.Equals(lanes.State, "unavailable", StringComparison.Ordinal)
            || string.Equals(lanes.State, "stale", StringComparison.Ordinal))
            ? lanes.Reason ?? "Sindri couldn't refresh agent usage."
            : null;
    }
}
