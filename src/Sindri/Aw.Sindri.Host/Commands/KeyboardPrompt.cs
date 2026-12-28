namespace Aw.Sindri.Host.Commands;

/// <summary>Where a command asks for a typed yes and reads the answer ('onyx down --purge', 'workshop approve').</summary>
/// <param name="Input">Where the answer is read.</param>
/// <param name="Question">Where the question is asked (standard error).</param>
/// <param name="Terminal">Whether standard input and output are a terminal; the yes is asked only there, so a piped "yes" does nothing.</param>
internal sealed record KeyboardPrompt(TextReader Input, TextWriter Question, bool Terminal);
