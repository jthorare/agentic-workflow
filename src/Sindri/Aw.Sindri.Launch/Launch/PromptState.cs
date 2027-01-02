using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>An agent's prompt right before a line is typed.</summary>
/// <param name="Hindrance">Why no line may be typed, or null.</param>
/// <param name="Boxed">Whether Claude Code's input box shows. It must show the line then before Enter is pressed.</param>
internal readonly record struct PromptState(CardReplySend? Hindrance, bool Boxed);
