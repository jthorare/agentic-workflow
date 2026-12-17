namespace Aw.Sindri.Core.Evolve;

/// <summary>What happened to one review finding at the final head, as the review receipt records it (plan position 03 of issue 5222).</summary>
internal enum CorrectionDisposition
{
    /// <summary>The finding was real and a fix for it landed; the only disposition that supports a correction.</summary>
    ConfirmedFix,

    /// <summary>The owner kept the behavior on purpose; counted against the correction, never for it.</summary>
    AcceptedTradeoff,

    /// <summary>The finding was wrong; counted against the correction.</summary>
    FalsePositive,

    /// <summary>The reply to the finding failed to post or to resolve its thread.</summary>
    FailedReply,

    /// <summary>The finding was still open when the receipt was written.</summary>
    Unresolved,
}
