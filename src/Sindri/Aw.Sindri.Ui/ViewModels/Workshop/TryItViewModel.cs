using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

#pragma warning disable CA1001 // why: the source has no timer and holds no resource; a new card or Leave cancels it and makes the next
/// <summary>
/// "Try it" (issue 7050): runs the app of a card's worktree and shows it in the Workshop. Only the newest card asked for is followed;
/// another one's app keeps running in Sindri and is found again when its card is tried.
/// Ported from Clawban, blood/screens/work/trial.blood and blood/screens/workshop/setup.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
/// <param name="api">Sindri's API.</param>
/// <param name="url">Sindri's address, or null while it isn't known.</param>
/// <param name="clock">The time between two looks at a run.</param>
internal sealed partial class TryItViewModel(ISindriApi api, Func<Uri?> url, TimeProvider clock) : ObservableObject
{
    private const string NoFileCode = "SND-WORKSHOP-001";
    private const string BadFileCode = "SND-WORKSHOP-002";
    private const string ChangedCode = "SND-WORKSHOP-003";
    private const string NotApprovedCode = "SND-WORKSHOP-005";
    private const string RunsCode = "SND-WORKSHOP-006";

    private static readonly TimeSpan _whileStarting = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _whileLive = TimeSpan.FromSeconds(2);

    private CancellationTokenSource _asked = new();
    private TryTarget? _target;
    private string _worktree = string.Empty;
    private WorkshopView? _workshop;
    private string? _run;
    private bool _stopWanted;
    private string _repo = string.Empty;
    private bool _hasNoBoard;

    /// <summary>Opens the page of a ready app.</summary>
    internal Action<WorkshopPageTarget>? ShowPage { get; set; }

    /// <summary>Takes the app's page away.</summary>
    internal Action? ClosePage { get; set; }

    /// <summary>Goes back to the card.</summary>
    internal Action? BackToCard { get; set; }

    /// <summary>Where it stands.</summary>
    public TryStage Stage { get; private set; }

    /// <summary>The card's title.</summary>
    public string CardTitle => _target?.Title ?? string.Empty;

    /// <summary>The heading of the state.</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>One or two sentences under it; empty when there is nothing to say.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>A line about an action or a read that didn't work, beside content that stays.</summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>The steps.</summary>
    public IReadOnlyList<TryStepRow> Steps { get; private set; } = [];

    /// <summary>What differs from the steps approved before.</summary>
    public IReadOnlyList<string> Changes { get; private set; } = [];

    /// <summary>The last lines of the step that runs or failed.</summary>
    public string Lines { get; private set; } = string.Empty;

    /// <summary>True while a call that changes something is on its way.</summary>
    public bool IsBusy { get; private set; }

    /// <summary>True when "Try it" is open.</summary>
    public bool IsOpen => Stage != TryStage.None;

    /// <summary>True while the panel covers the page; a live app shows its page instead.</summary>
    public bool IsPanelShown => Stage is not (TryStage.None or TryStage.Live);

    /// <summary>True while the app's page shows.</summary>
    public bool IsLive => Stage == TryStage.Live;

    /// <summary>True when something is on its way.</summary>
    public bool IsWorking => Stage is TryStage.Reading or TryStage.Starting;

    public bool HasText => Text.Length > 0;

    public bool HasNote => Note.Length > 0;

    public bool HasSteps => Steps.Count > 0;

    public bool HasChanges => Changes.Count > 0;

    public bool HasLines => Lines.Length > 0;

    /// <summary>True when an agent can be asked to write the workshop file.</summary>
    public bool CanAskAgent => Stage == TryStage.NoFile && !_hasNoBoard;

    public bool CanOpenSetupCard => Stage == TryStage.Asked && OpenCard is not null;

    /// <summary>True when there is no board to put the setup card on.</summary>
    public bool CanOpenWork => Stage == TryStage.NoFile && _hasNoBoard;

    public bool CanApprove => Stage == TryStage.Ask;

    public bool CanCancel => Stage == TryStage.Starting;

    public bool CanStopAgain => Stage == TryStage.Stuck;

    public bool CanStartAgain => Stage is TryStage.Stopped or TryStage.Crashed or TryStage.Failed;

    public bool CanLookAgain => Stage == TryStage.NoFile;

    public bool CanRetry => Stage == TryStage.Error;
}
#pragma warning restore CA1001
