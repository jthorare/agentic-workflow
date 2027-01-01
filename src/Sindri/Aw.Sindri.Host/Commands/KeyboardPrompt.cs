namespace Aw.Sindri.Host.Commands;

/// <summary>Where a command asks for a typed yes and reads the answer ('onyx down --purge', 'workshop approve').</summary>
/// <param name="Input">Where the answer is read.</param>
/// <param name="Question">Where the question is asked (standard error).</param>
/// <param name="Terminal">Whether a terminal is there; the yes is asked only there, so a piped "yes" does nothing.</param>
internal sealed record KeyboardPrompt(TextReader Input, TextWriter Question, bool Terminal)
{
    /// <summary>Whether a person sits at the terminal: all three of its streams are the terminal's, because the steps and the question are printed there too.</summary>
    /// <param name="inputRedirected">Standard input comes from somewhere else.</param>
    /// <param name="outputRedirected">Standard output goes somewhere else.</param>
    /// <param name="errorRedirected">Standard error goes somewhere else.</param>
    /// <returns>True when none does.</returns>
    internal static bool AtTerminal(bool inputRedirected, bool outputRedirected, bool errorRedirected) => !(inputRedirected || outputRedirected || errorRedirected);
}
