namespace Aw.Sindri.Core.FixProofs;

/// <summary>How a board's proof command ended.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Stdout">The end of what it printed.</param>
/// <param name="Stderr">The end of what it complained about, scrubbed and with its control characters made visible; it may have several lines.</param>
/// <param name="Pack">The pack it wrote, or null when it wrote none or its mode prints outcomes instead.</param>
/// <param name="Pictures">The before and after pictures it wrote.</param>
public sealed record ProofCommandRun(
    int ExitCode, string Stdout, string Stderr,
    ReadOnlyMemory<byte>? Pack, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> Pictures);
