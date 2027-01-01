using System.Globalization;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>
/// The Projects tab: what waits on the owner, the owner's own projects, all of them, and the Linear issues to triage. A project opens as its own page, beside
/// the list on the open phone. What was read stays on the screen while the link is gone.
/// </summary>
internal sealed partial class ProjectsViewModel : ObservableObject, IPhoneTab
{
    private static readonly ProjectView[] _views = [ProjectView.NeedsMe, ProjectView.MyWork, ProjectView.All, ProjectView.Triage];
    private static readonly ProjectGrouping[] _groupings = [ProjectGrouping.State, ProjectGrouping.Health, ProjectGrouping.None];

    private readonly PhoneTabContext _context;
    private readonly List<PhoneProjectSheetViewModel> _shown = [];

    // Every project seen so far keeps its object, so notes typed on it are there when it shows again.
    private readonly Dictionary<string, PhoneProjectSheetViewModel> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<ProjectView, string> _left = [];
    private ProjectList? _list;
    private ProjectView _view = ProjectView.NeedsMe;
    private int _generation;

    /// <summary>The projects of one computer.</summary>
    /// <param name="context">The computer.</param>
    internal ProjectsViewModel(PhoneTabContext context)
    {
        _context = context;
        Triage = new PhoneTriageViewModel(context, ShowViews);
        Panes = new ListDetail(_shown, pages: true);
        Panes.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ListDetail.ListSpan), StringComparison.Ordinal))
            {
                MarkPicked();
            }
        };
        _turns = _views.ToDictionary(static v => v, v => new PhoneCommand(() => Turn(v)));
        _sorts = Enum.GetValues<PhoneProjectSort>().ToDictionary(static s => s, s => new PhoneCommand(() => Arrange(s, _grouping)));
        _groups = _groupings.ToDictionary(static g => g, g => new PhoneCommand(() => Arrange(_sort, g)));
        Reload = new PhoneCommand(Load);
        Back = new PhoneCommand(Leave);
        ToggleOptions = new PhoneCommand(() => ShowsOptions = !ShowsOptions);
        ClearSearch = new PhoneCommand(() => Search = string.Empty);
        OpenAdd = new PhoneCommand(BeginAdd);
        ShowViews();
    }

    public ListDetail Panes { get; }

    public PhoneTriageViewModel Triage { get; }

    /// <summary>Gets the four parts of the tab.</summary>
    public IReadOnlyList<PhoneChoice> Views { get; private set => Set(ref field, value); } = [];

    public bool IsTriage => _view == ProjectView.Triage;

    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets why the last read failed, or null.</summary>
    public string? Problem
    {
        get;
        private set
        {
            Set(ref field, value);
            PlaceProblem();
        }
    }

    /// <summary>Gets <see cref="Problem"/> while no project shows: it stands where the list would.</summary>
    public string? ProblemOver => Lines.Count == 0 && !Panes.IsPage ? Problem : null;

    /// <summary>Gets <see cref="Problem"/> while projects show: it stands under them, so that none moves under a finger.</summary>
    public string? ProblemUnder => ProblemOver is null ? Problem : null;

    /// <summary>Gets what the last tap did, or null.</summary>
    public string? Said
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Gone));
        }
    }

    /// <summary>Gets what the page of a project that left the list says.</summary>
    public string Gone => Said ?? "This project isn't in this list any more.";

    /// <summary>Gets what is missing from the list, such as the PRs Sindri couldn't read, or null.</summary>
    public string? Missing { get; private set => Set(ref field, value); }

    public string? Empty { get; private set => Set(ref field, value); }

    public string? EmptyHint { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the search is what leaves nothing.</summary>
    public bool IsNoMatch { get; private set => Set(ref field, value); }

    public string? Badge { get; private set => Set(ref field, value); }

    public PhoneCommand Reload { get; }

    public PhoneCommand Back { get; }

    public string BackLabel => "Back to " + ProjectWords.Of(_view);

    public PhoneCommand OpenAdd { get; }

    /// <summary>Gets the sheet that adds a project while it is open, or null.</summary>
    public PhoneProjectAddViewModel? Add { get; private set => Set(ref field, value); }

    /// <summary>The sheet wants to close. Words typed in it keep it open until the person lets them go.</summary>
    /// <returns>Whether it is closed.</returns>
    internal bool CloseAdd()
    {
        if (Add?.MayClose() == false)
        {
            return false;
        }

        Add = null;
        return true;
    }

    /// <summary>Closes the sheet with what was typed in it.</summary>
    internal void DropAdd() => Add = null;

    /// <summary>Shows one of the four parts. The project that was picked there is picked again.</summary>
    /// <param name="view">The part.</param>
    internal void Turn(ProjectView view)
    {
        if (view == _view)
        {
            return;
        }

        if (Panes.Picked?.Id is { } id)
        {
            _left[_view] = id;
        }

        (_view, Said) = (view, null);
        Panes.Forget();
        if (_left.TryGetValue(view, out var back) && InView().Any(c => string.Equals(c.Id, back, StringComparison.Ordinal)))
        {
            Show();
            Panes.Lead(back);
        }
        else
        {
            Show();
        }

        OnChanged(nameof(IsTriage));
        OnChanged(nameof(BackLabel));
        if (IsTriage)
        {
            Triage.Retry.Execute(parameter: null);
        }
    }

    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = _list is null;
        var triage = IsTriage || !Triage.WasRead ? Triage.Retry.Run() : Task.CompletedTask;
        var read = await _context.Api.Projects(_context.Address(), all: true, CancellationToken.None).ConfigureAwait(true);
        if (generation == _generation)
        {
            IsLoading = false;
            Problem = read.IsError ? ProjectWords.Failed(_context, read.Error) : null;
            if (!read.IsError)
            {
                _list = read.Value;
                Show();
            }
        }

        await triage.ConfigureAwait(true);
    }

    private Task ReadAgain(string? said)
    {
        Said = said;
        return Load();
    }

    private void Leave()
    {
        if (Panes.Picked is PhoneProjectSheetViewModel { IsEditing: true } sheet)
        {
            sheet.Leave(() => Panes.Back.Execute(parameter: null));
        }
        else
        {
            Panes.Back.Execute(parameter: null);
        }
    }

    private void BeginAdd()
    {
        Said = null;
        Add = new PhoneProjectAddViewModel(_context, Added);
        Add.Load.Execute(parameter: null);
    }

    private async Task Added(string id, string name)
    {
        Add = null;
        await Load().ConfigureAwait(true);
        // why: an attached project isn't the owner's work, so only All is sure to hold it
        Turn(ProjectView.All);
        Search = string.Empty;
        Panes.Lead(id);
        Said = Labels.ProjectAdded(name) + ".";
    }

    private void PlaceProblem()
    {
        OnChanged(nameof(ProblemOver));
        OnChanged(nameof(ProblemUnder));
    }

    private void ShowViews()
    {
        IReadOnlyList<PhoneChoice> now = [.. _views.Select(v => new PhoneChoice(ProjectWords.Count(ProjectWords.Of(v), CountOf(v)), v == _view, _turns[v]))];
        // why: new choices are new buttons, and one replaced between a finger's press and its lift loses the tap
        Views = now.SequenceEqual(Views) ? Views : now;
        var waits = CountOf(ProjectView.NeedsMe);
        Badge = waits > 0 ? waits.ToString(CultureInfo.InvariantCulture) : null;
    }

    private int CountOf(ProjectView view) =>
        view == ProjectView.Triage ? Triage.Count : _list?.Projects.Count(c => ProjectRows.InView(view, c)) ?? 0;
}
