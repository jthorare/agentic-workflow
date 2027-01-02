using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Install;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Host;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Install;

/// <summary>A registered handler that never matches its event is a guard that is off without anyone seeing it. These read the real codecs and handlers.</summary>
public sealed class RegistrationCoverageTests
{
    private static ServiceProvider Services() => Composition.Compose(
        new ServiceCollection(), static name => name == "AW_LOG_LEVEL" ? "none" : null, new FakeTimeProvider()).BuildServiceProvider();

    // The tool calls an agent can send on one event, in that agent's own shape.
    private static IEnumerable<string> Payloads(ProviderKind provider, string eventName)
    {
        if (provider == ProviderKind.Antigravity)
        {
            yield return $$"""{"hookEventName":"{{eventName}}","conversationId":"s1","cwd":"/tmp","invocationNum":0,"toolCall":{"name":"run_command","id":"c","args":{"CommandLine":"ls"} } }""";
            yield break;
        }

        string[] tools = provider == ProviderKind.Cursor ? ["Shell", "Task", "Write"] : ["Bash", "Agent", "SendMessage", "Write"];
        foreach (var tool in tools)
        {
            yield return $$"""{"hook_event_name":"{{eventName}}","session_id":"s1","conversation_id":"s1","cwd":"/tmp","command":"ls","task":"t","tool_call_id":"c","text":"t","prompt":"p","tool_name":"{{tool}}","tool_input":{"command":"ls"} }""";
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_registered_handler_matches_its_event()
    {
        using var services = Services();
        using var scope = services.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IHookHandler>().ToDictionary(static h => h.Name, StringComparer.Ordinal);
        var codecs = scope.ServiceProvider.GetRequiredService<ProtocolCodecRegistry>();
        var dead = new List<string>();
        foreach (var provider in Enum.GetValues<ProviderKind>())
        {
            foreach (var (row, name) in HookPacks.Rows.Where(static r => r.Handler != HookPacks.Permission).SelectMany(r => r.Events(provider).Select(e => (r, e))))
            {
                Assert.True(HookEventKindNames.TryParseAny(name, out var kind), name);
                var options = new HookExecutionOptions { Provider = provider, Event = kind };
                if (!Payloads(provider, name).Any(p => handlers[row.Handler].Handles(codecs.Get(provider).Decode(p, options))))
                {
                    dead.Add($"{provider} {name} {row.Handler}");
                }
            }
        }

        Assert.Empty(dead);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_handler_is_in_exactly_one_pack()
    {
        using var services = Services();
        using var scope = services.CreateScope();

        Assert.Equal(
            scope.ServiceProvider.GetServices<IHookHandler>().Select(static h => h.Name).Append(HookPacks.Permission).Order(StringComparer.Ordinal),
            HookPacks.Rows.Select(static r => r.Handler).Order(StringComparer.Ordinal));
    }
}
