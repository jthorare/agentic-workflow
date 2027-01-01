using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The RemoteLink error catalogue (codes AW-LINK-NNN).</summary>
public static class RemoteLinkErrors
{
    /// <summary>AW-LINK-001.</summary>
    public static readonly ErrorDefinition Invalid = new("AW-LINK-001", ErrorKind.Invalid, "RemoteLink input failed validation");

    /// <summary>AW-LINK-002.</summary>
    public static readonly ErrorDefinition Busy = new("AW-LINK-002", ErrorKind.Conflict, "Another call on this computer's link is still running");

    /// <summary>AW-LINK-003.</summary>
    public static readonly ErrorDefinition NotNow = new("AW-LINK-003", ErrorKind.Conflict, "The link is in a state where this call has no meaning");

    /// <summary>AW-LINK-004.</summary>
    public static readonly ErrorDefinition UnknownComputer = new("AW-LINK-004", ErrorKind.NotFound, "No link exists for this computer; connect first");

    /// <summary>AW-LINK-005.</summary>
    public static readonly ErrorDefinition KeyLineInvalid = new("AW-LINK-005", ErrorKind.Invalid,
        "The key line is not one the phone writes into authorized_keys");

    /// <summary>AW-LINK-006.</summary>
    public static readonly ErrorDefinition AnswerUnreadable = new("AW-LINK-006", ErrorKind.Invalid, "The computer's answer could not be read");

    /// <summary>AW-LINK-007.</summary>
    public static readonly ErrorDefinition PairRefused = new("AW-LINK-007", ErrorKind.Forbidden, "The computer's Sindri refused to pair this phone");

    /// <summary>AW-LINK-008.</summary>
    public static readonly ErrorDefinition ForwardFailed = new("AW-LINK-008", ErrorKind.Unavailable, "The port forward could not be opened");

    /// <summary>AW-LINK-009.</summary>
    public static readonly ErrorDefinition ForwardRefused = new("AW-LINK-009", ErrorKind.Forbidden, "The computer refuses port forwards");

    /// <summary>Every RemoteLink error, for ErrorCatalogue.Validate.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } = [Invalid, Busy, NotNow, UnknownComputer, KeyLineInvalid, AnswerUnreadable, PairRefused,
        ForwardFailed, ForwardRefused];
}
