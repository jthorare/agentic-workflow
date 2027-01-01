using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>Environment adapter backed by the composition-supplied lookup delegate.</summary>
internal sealed class HookEnvironment(HooksSettings settings) : IHookEnvironment
{
    public string? GetVariable(string name) => settings.Get(name);
}
