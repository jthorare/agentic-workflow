namespace Aw.Sindri.Core.Launch;

/// <summary>What a pane source does after one capture.</summary>
/// <param name="Emit">True when the capture goes out as a frame; false when the screen did not change and the frame is skipped.</param>
/// <param name="Wait">The time until the next capture, or null when capturing is paused until a key, a scroll or a new <see cref="PaneAttention"/> wakes it.</param>
public readonly record struct TerminalPollStep(bool Emit, TimeSpan? Wait);
