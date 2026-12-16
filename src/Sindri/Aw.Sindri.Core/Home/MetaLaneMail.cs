namespace Aw.Sindri.Core.Home;

/// <summary>One message the meta sent a non-Claude lane that the lane has not settled yet (meta.db lane_mail with settled_at NULL).</summary>
/// <param name="Seq">The row's sequence number.</param>
/// <param name="Lane">The lane it went to.</param>
/// <param name="Text">The message.</param>
/// <param name="At">When the meta sent it.</param>
/// <param name="DeliveredAt">When the lane's hook delivered it, or null while it waits.</param>
public sealed record MetaLaneMail(long Seq, string Lane, string Text, DateTimeOffset At, DateTimeOffset? DeliveredAt);
