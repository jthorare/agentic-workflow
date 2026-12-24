namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>What a connection did while it was watched.</summary>
internal enum Ending
{
    /// <summary>It stayed open and said nothing.</summary>
    Open,

    /// <summary>It sent something.</summary>
    Spoke,

    /// <summary>It closed and said nothing.</summary>
    Closed,
}
