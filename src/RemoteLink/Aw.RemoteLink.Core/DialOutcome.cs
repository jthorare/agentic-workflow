namespace Aw.RemoteLink.Core;

/// <summary>How a dial ended: a live link, a question for the person, or a failure.</summary>
internal sealed record DialOutcome
{
    private DialOutcome()
    {
    }

    /// <summary>Gets the live link, or null.</summary>
    internal LiveLink? Live { get; private init; }

    /// <summary>Gets the failure, or null.</summary>
    internal LinkFailure? Failure { get; private init; }

    /// <summary>Gets what the library or the computer said, or null.</summary>
    internal string? Detail { get; private init; }

    /// <summary>Gets the two installs of a <see cref="LinkFailure.ComputerChanged"/>, or null.</summary>
    internal InstallChange? Change { get; private init; }

    /// <summary>Gets the host key to ask the person about, or null.</summary>
    internal HostKeySeen? HostKey { get; private init; }

    /// <summary>A dial that worked.</summary>
    /// <param name="live">The link.</param>
    /// <returns>The outcome.</returns>
    internal static DialOutcome Ok(LiveLink live) => new() { Live = live };

    /// <summary>A dial that failed.</summary>
    /// <param name="failure">Why.</param>
    /// <param name="detail">More, or null.</param>
    /// <returns>The outcome.</returns>
    internal static DialOutcome Stop(LinkFailure failure, string? detail = null) => new() { Failure = failure, Detail = detail };

    /// <summary>A dial that met another Sindri.</summary>
    /// <param name="change">The two installs.</param>
    /// <returns>The outcome.</returns>
    internal static DialOutcome Stop(InstallChange change) => new() { Failure = LinkFailure.ComputerChanged, Change = change };

    /// <summary>A dial that waits for the person to trust a host key.</summary>
    /// <param name="seen">The question.</param>
    /// <returns>The outcome.</returns>
    internal static DialOutcome Ask(HostKeySeen seen) => new() { HostKey = seen };

    /// <summary>The state of an outcome that isn't a live link; a live link goes through <see cref="LinkStateBox.Prove"/>.</summary>
    /// <returns>The state.</returns>
    internal LinkState ToState()
    {
        if (HostKey is { } key)
        {
            return LinkState.CheckingHostKey(key);
        }

        return Change is { } change ? LinkState.Failed(change) : LinkState.Failed(Failure ?? LinkFailure.Other, Detail);
    }
}
