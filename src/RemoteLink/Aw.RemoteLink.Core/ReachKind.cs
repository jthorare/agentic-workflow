namespace Aw.RemoteLink.Core;

/// <summary>What answered on the forwarded port.</summary>
public enum ReachKind
{
    /// <summary>Nothing answered.</summary>
    NoAnswer,

    /// <summary>Something answered that is not a Sindri remote port.</summary>
    NotSindri,

    /// <summary>A Sindri remote port answered with its install id.</summary>
    Sindri,
}
