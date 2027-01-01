namespace Aw.Hooks.Core.Ports;

/// <summary>Scrubs sensitive tokens from diagnostic text before it leaves the hook process.</summary>
public interface ITextScrubber
{
    /// <summary>Scrubs <paramref name="text"/> using the shared redaction rules.</summary>
    /// <param name="text">Input text.</param>
    /// <returns>Scrubbed text.</returns>
    public string Scrub(string text);
}
