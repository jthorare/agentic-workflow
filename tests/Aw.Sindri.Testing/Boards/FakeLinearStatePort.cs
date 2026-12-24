using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The in-memory <see cref="ILinearStatePort"/>: one issue, ENG-12 in 'In Progress', and the runs a test bound to its card. Passes <see cref="LinearStatePortContract"/>.</summary>
public sealed class FakeLinearStatePort : ILinearStatePort
{
    private static readonly string[] _states = ["Todo", "In Progress", "In Review", "Done"];

    private readonly Dictionary<WorkflowRunId, bool> _handsOff = [];
    private readonly List<LinearStateMove> _asked = [];
    private string _stored = "In Progress";

    /// <summary>Gets every move asked for, in order.</summary>
    public IReadOnlyList<LinearStateMove> Asked => _asked;

    /// <summary>Gets or sets the name of the state the issue has in Linear; setting it is a person's change that the port has not seen.</summary>
    public string InLinear { get; set; } = "In Progress";

    /// <summary>Gets how many changes were sent.</summary>
    public int Sent { get; private set; }

    /// <summary>Binds a run to the issue's card.</summary>
    /// <param name="run">The run.</param>
    /// <param name="handsOff">Whether the card is hands-off.</param>
    /// <returns>The same instance.</returns>
    public FakeLinearStatePort Bind(WorkflowRunId run, bool handsOff = false)
    {
        _handsOff[run] = handsOff;
        return this;
    }

    /// <inheritdoc/>
    public ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        _asked.Add(move);
        return ValueTask.FromResult(Answer(move));
    }

    private Result<LinearStateMoved> Answer(LinearStateMove move)
    {
        if (!_handsOff.TryGetValue(move.Run, out var handsOff))
        {
            return SindriErrors.GraphBlockFailed.With("this run is bound to no board card");
        }

        if (handsOff)
        {
            return SindriErrors.CardHandsOff.With("the card is hands-off");
        }

        if (_states.FirstOrDefault(s => string.Equals(s, move.State, StringComparison.OrdinalIgnoreCase)) is not { } target)
        {
            return SindriErrors.GraphBlockFailed.With($"no state '{move.State}' (fix: use one of {string.Join(", ", _states.Select(static s => $"'{s}'"))})");
        }

        if (string.Equals(InLinear, target, StringComparison.Ordinal))
        {
            return new LinearStateMoved("ENG-12", target, Moved: false, Id(target));
        }

        if (!string.Equals(InLinear, _stored, StringComparison.Ordinal))
        {
            return SindriErrors.GraphBlockFailed.With($"ENG-12 is in '{InLinear}' in Linear, not in '{_stored}'")
                .WithExtension(LinearStateMoved.IssueField, LinearChangeFields.Text("ENG-12"))
                .WithExtension(LinearStateMoved.SeenField, LinearChangeFields.Text(Id(InLinear)));
        }

        (InLinear, _stored, Sent) = (target, target, Sent + 1);
        return new LinearStateMoved("ENG-12", target, Moved: true, Id(target));
    }

    private static string Id(string state) => "state:" + state;
}
