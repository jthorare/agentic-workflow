namespace Aw.Hooks.Core.Ports;

/// <summary>Reads environment values needed by protocol codecs and sandbox flags behind a Core port.</summary>
public interface IHookEnvironment
{
    /// <summary>Gets an environment variable value, or null when unset.</summary>
    /// <param name="name">Variable name.</param>
    /// <returns>The value, or null.</returns>
    public string? GetVariable(string name);
}
