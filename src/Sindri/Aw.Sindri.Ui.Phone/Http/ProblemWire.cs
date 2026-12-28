namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>The part of a refused call's answer that names why.</summary>
/// <param name="Title">The code, such as 'SND-REMOTE-009'.</param>
internal sealed record ProblemWire(string? Title = null);
