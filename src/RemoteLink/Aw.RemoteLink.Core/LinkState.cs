namespace Aw.RemoteLink.Core;

/// <summary>Where a link stands. Build one with the factories; a view switches on <see cref="Phase"/>.</summary>
public sealed record LinkState
{
    private LinkState(LinkPhase phase)
    {
        Phase = phase;
    }

    /// <summary>Gets the idle state.</summary>
    public static LinkState Idle { get; } = new(LinkPhase.Idle);

    /// <summary>Gets the state while the connection opens.</summary>
    public static LinkState Reaching { get; } = new(LinkPhase.Reaching);

    /// <summary>Gets the state while the phone signs in.</summary>
    public static LinkState SigningIn { get; } = new(LinkPhase.SigningIn);

    /// <summary>Gets the state while the phone's key is added on the computer.</summary>
    public static LinkState InstallingKey { get; } = new(LinkPhase.InstallingKey);

    /// <summary>Gets the state while Sindri's status is read.</summary>
    public static LinkState CheckingSindri { get; } = new(LinkPhase.CheckingSindri);

    /// <summary>Gets the state between two tries at a Sindri whose remote port is still opening.</summary>
    public static LinkState WaitingForSindri { get; } = new(LinkPhase.CheckingSindri) { IsSindriStarting = true };

    /// <summary>Gets a value indicating whether the computer is still starting and the next try waits, in <see cref="WaitingForSindri"/>.</summary>
    public bool IsSindriStarting { get; private init; }

    /// <summary>Gets the state while the phone pairs.</summary>
    public static LinkState Pairing { get; } = new(LinkPhase.Pairing);

    /// <summary>Gets the state while the port opens.</summary>
    public static LinkState OpeningPort { get; } = new(LinkPhase.OpeningPort);

    /// <summary>Gets the state of a link that worked before the app slept and is not proven yet.</summary>
    public static LinkState CheckingLink { get; } = new(LinkPhase.CheckingLink);

    /// <summary>Gets the step.</summary>
    public LinkPhase Phase { get; }

    /// <summary>Gets the key to trust, in <see cref="LinkPhase.CheckingHostKey"/>.</summary>
    public HostKeySeen? HostKey { get; private init; }

    /// <summary>Gets the loopback port of the forward, in <see cref="LinkPhase.Connected"/>.</summary>
    public int? LocalPort { get; private init; }

    /// <summary>Gets the try number, from 1, in <see cref="LinkPhase.Reconnecting"/>.</summary>
    public int Attempt { get; private init; }

    /// <summary>Gets why the link failed, in <see cref="LinkPhase.Failed"/>.</summary>
    public LinkFailure? Failure { get; private init; }

    /// <summary>Gets what the last try met, in <see cref="LinkPhase.Reconnecting"/> and after <see cref="LinkFailure.ConnectionLost"/>; null before a try failed, and when the phone's own key was refused.</summary>
    public LinkFailure? LastTry { get; internal init; }

    /// <summary>Gets when the next try dials, in <see cref="LinkPhase.Reconnecting"/> of a link with <see cref="LinkEnvironment.KeepTrying"/>; null when a try is made at once.</summary>
    public DateTimeOffset? NextTry { get; init; }

    /// <summary>Gets a value indicating whether this phone couldn't use its own saved key, so no try reached the computer: in <see cref="LinkPhase.Reconnecting"/> and <see cref="LinkPhase.Failed"/>.</summary>
    public bool KeyUnusable { get; internal init; }

    /// <summary>Gets a cleaned line from the computer or the transport that says more, in <see cref="LinkPhase.Failed"/>; never a secret.</summary>
    public string? Detail { get; private init; }

    /// <summary>Gets which install was expected and which one answered, when <see cref="Failure"/> is <see cref="LinkFailure.ComputerChanged"/>.</summary>
    public InstallChange? InstallChange { get; private init; }

    /// <summary>Makes the state that waits for the person to trust a host key.</summary>
    /// <param name="seen">The key and, for a changed key, the old one.</param>
    /// <returns>The state.</returns>
    public static LinkState CheckingHostKey(HostKeySeen seen) => new(LinkPhase.CheckingHostKey) { HostKey = seen };

    /// <summary>Makes the connected state.</summary>
    /// <param name="localPort">The loopback port that reaches the computer's Sindri.</param>
    /// <returns>The state.</returns>
    public static LinkState Connected(int localPort) => new(LinkPhase.Connected) { LocalPort = localPort };

    /// <summary>Makes the state of a link that dropped and is made again.</summary>
    /// <param name="attempt">The try, from 1.</param>
    /// <param name="detail">What ended the link, or what the last try met, or null.</param>
    /// <param name="lastTry">Why the last try failed, or null.</param>
    /// <returns>The state.</returns>
    public static LinkState Reconnecting(int attempt, string? detail = null, LinkFailure? lastTry = null) =>
        new(LinkPhase.Reconnecting) { Attempt = attempt, Detail = detail is null ? null : LinkRules.Clean(detail), LastTry = lastTry };

    /// <summary>Makes a failed state.</summary>
    /// <param name="failure">Why.</param>
    /// <param name="detail">More, or null; it is cleaned and cut here.</param>
    /// <returns>The state.</returns>
    public static LinkState Failed(LinkFailure failure, string? detail = null) =>
        new(LinkPhase.Failed) { Failure = failure, Detail = detail is null ? null : LinkRules.Clean(detail) };

    /// <summary>Makes the failed state of a computer behind which another Sindri answers.</summary>
    /// <param name="change">The two installs.</param>
    /// <returns>The state.</returns>
    public static LinkState Failed(InstallChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return new(LinkPhase.Failed) { Failure = LinkFailure.ComputerChanged, Detail = LinkRules.Clean(change.ToString()), InstallChange = change };
    }
}
