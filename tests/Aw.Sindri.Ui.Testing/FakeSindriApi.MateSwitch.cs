using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The Mate switch call of <see cref="FakeSindriApi"/> (issue 5696).</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>Every SwitchMate body sent, in order.</summary>
    public List<SwitchMateBody> MateSwitches { get; } = [];

    /// <summary>When set, SwitchMate answers this refusal and leaves <see cref="MateStatus"/> alone.</summary>
    public Error? SwitchMateError { get; set; }

    /// <summary>When set, handles SwitchMate directly so a test can hold or shape the reply.</summary>
    public Func<SwitchMateBody, Task<Result<MateStatusView>>>? OnSwitchMate { get; set; }

    /// <summary>The token the last SwitchMate call carried; a test checks closing the drawer did not cancel it.</summary>
    public CancellationToken LastSwitchMateToken { get; private set; }

    /// <inheritdoc />
    public Task<Result<MateStatusView>> SwitchMate(Uri api, SwitchMateBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        lock (_gate)
        {
            _boardCalls.Add("mate switch");
            MateSwitches.Add(body);
            LastSwitchMateToken = cancellationToken;
        }

        if (OnSwitchMate is { } handler)
        {
            return handler(body);
        }

        if (SwitchMateError is { } refused)
        {
            return Held<MateStatusView>("mate switch", refused);
        }

        lock (_gate)
        {
            MateStatus = MateStatus with
            {
                State = "running",
                ForwarderPort = MateStatus.ForwarderPort ?? 4242,
                Provider = body.Provider ?? MateStatus.Provider,
                Model = body.Model ?? (string.Equals(body.Provider, MateStatus.Provider, StringComparison.Ordinal) ? MateStatus.Model : null),
            };
        }

        return Held<MateStatusView>("mate switch", MateStatus);
    }
}
