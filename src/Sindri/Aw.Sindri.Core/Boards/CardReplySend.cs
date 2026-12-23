namespace Aw.Sindri.Core.Boards;

/// <summary>What became of one typed line.</summary>
public enum CardReplySend
{
    /// <summary>Nothing was typed.</summary>
    Refused = 1,

    /// <summary>The line and Enter arrived.</summary>
    Sent,

    /// <summary>Some of it may have arrived.</summary>
    Unknown,
}
