namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>A refusal by Sindri; its title is the error's code.</summary>
internal sealed record PushProblemWire(string? Title = null);
