namespace Aw.Context.Core.Linear;

/// <summary>Sent, and no answer came (SND-LINEAR-011), and the one re-read afterwards didn't find the write either. A create and a status update are found by their client id, an edit by the sent fields' values. The caller may retry with the same client id.</summary>
public sealed record LinearProjectWriteUnknown : LinearProjectWriteOutcome;
