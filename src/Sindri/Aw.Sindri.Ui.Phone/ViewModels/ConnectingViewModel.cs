using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The steps of a connect, each ticked when the next one starts. A password sign-in dials twice; a step that was ticked stays ticked.</summary>
internal sealed class ConnectingViewModel : ObservableObject
{
    private readonly Computer _computer;
    private int _now;
    private bool _starting;

    /// <summary>The screen of one connect.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="cancel">What Cancel does.</param>
    internal ConnectingViewModel(Computer computer, Func<Task> cancel)
    {
        (_computer, Cancel) = (computer, new PhoneCommand(cancel));
    }

    /// <summary>Gets the computer's name.</summary>
    public string Name => _computer.Name;

    /// <summary>Gets the steps, in order.</summary>
    public IReadOnlyList<ConnectStep> Steps =>
    [
        Step(0, PhoneLabels.Reaching(_computer.Host), PhoneLabels.Reached(_computer.Host)),
        Step(1, PhoneLabels.SigningIn(_computer.User), PhoneLabels.SignedIn(_computer.User)),
        Step(2, PhoneLabels.CheckingSindri, PhoneLabels.CheckingSindri),
        Step(3, PhoneLabels.OpeningConnection, PhoneLabels.OpeningConnection),
        Step(4, PhoneLabels.PairingPhone, PhoneLabels.PairingPhone),
    ];

    /// <summary>Gets the words the line under the steps has when it is there: the screen keeps their room.</summary>
    public string Room => PhoneLabels.StillStarting(_computer.Name);

    /// <summary>Gets the line under the steps, or null.</summary>
    public string? Note => _starting ? Room : null;

    /// <summary>Gets a value indicating whether there is a line under the steps.</summary>
    public bool HasNote => Note is not null;

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }

    /// <summary>Follows the link: the ticks, and the line of a computer that is still starting.</summary>
    /// <param name="state">Where the link stands.</param>
    internal void Follow(LinkState state)
    {
        // why: the next try goes through the first steps again, so the line stays until a try gets past the status
        var starting = state.IsSindriStarting || (_starting && state.Phase is not (LinkPhase.OpeningPort or LinkPhase.Pairing));
        if (starting != _starting)
        {
            _starting = starting;
            OnChanged(nameof(Note));
            OnChanged(nameof(HasNote));
        }

        Follow(state.Phase);
    }

    /// <summary>Moves the ticks to where the link is.</summary>
    /// <param name="phase">The link's step.</param>
    internal void Follow(LinkPhase phase)
    {
        var now = phase switch
        {
            LinkPhase.SigningIn or LinkPhase.InstallingKey => 1,
            LinkPhase.CheckingSindri => 2,
            LinkPhase.OpeningPort => 3,
            LinkPhase.Pairing => 4,
            LinkPhase.Idle or LinkPhase.Reaching or LinkPhase.CheckingHostKey or LinkPhase.Connected or LinkPhase.Reconnecting or LinkPhase.Failed or LinkPhase.CheckingLink => 0,
            _ => 0,
        };
        if (now > _now)
        {
            _now = now;
            OnChanged(nameof(Steps));
        }
    }

    private ConnectStep Step(int index, string now, string done) => new(index < _now ? done : now, index < _now, index == _now);
}
