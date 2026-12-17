using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.PauseWorkflow;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.WorkflowWrites;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;
using HostWorkflowTools = Aw.Sindri.Host.Mcp.WorkflowTools;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>Activate and Pause are the owner's (workflows page spec §8): a session is refused with SND-AUTH-002 in the service and in the MCP tools, and nothing changes; the owner still activates and pauses.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionRefusalTests : IDisposable
{
    private readonly WorkflowWriteRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private static JsonNode Structured(CallToolResult result) => JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!;   // why: every tool result carries structuredContent

    private IDisposable EnterSession()
    {
        var launch = LaunchId.From("LCH-" + new string('0', 31) + "1");
        return _rig.Harness.Callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:launch:" + launch.Value, _rig.Harness.Ids.New<CommandId>(), _rig.Harness.Ids.New<CorrelationId>(), Repo: null, launch));
    }

    private IDisposable EnterHuman() =>
        _rig.Harness.Callers.Enter(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _rig.Harness.Ids.New<CommandId>(), _rig.Harness.Ids.New<CorrelationId>(), Repo: null));

    private ActivateWorkflowService Activate() => new(_rig.Workflows, _rig.Checker, _rig.Log, _rig.Harness.Callers, profiles: _rig.Harness.Profiles);

    private PauseWorkflowService Pause() => new(_rig.Workflows, _rig.Log, _rig.Harness.Callers);

    private ServiceProvider Services() => new ServiceCollection()
        .AddSingleton(AwJson.CreateOptions(SindriJsonContext.Default))
        .AddSingleton(_rig.Harness.Callers)
        .AddSingleton<IService<ActivateWorkflowRequest, ActivateWorkflowResponse>>(Activate())
        .AddSingleton<IService<PauseWorkflowRequest, PauseWorkflowResponse>>(Pause())
        .BuildServiceProvider();

    private static ValueTask<CallToolResult> Call(IServiceProvider services, string tool) =>
        HostWorkflowTools.Call(tool, services, new Dictionary<string, JsonElement>(StringComparer.Ordinal) { ["slug"] = JsonSerializer.SerializeToElement(Slug.Value) }, Token);

    private async Task Grant(string slug = "drift-check", int revision = 1, string suffix = "")
    {
        var hash = (await _rig.Workflows.GetRevision(Id, 1, Token)).Value.SpecHash;
        var loaded = SliceHarness.Profile();
        var permission = string.Create(CultureInfo.InvariantCulture, $"{slug}@{revision}:{hash}{suffix}");
        var settings = new WorkflowSettings { SessionActivation = permission };
        _rig.Harness.Profiles.Live = loaded with { Profile = loaded.Profile with { Workflow = settings } };
    }

    [Fact]
    public async Task An_exact_live_grant_allows_first_activation_through_MCP_but_cannot_undo_a_pause()
    {
        await _rig.Seed();
        await using var services = Services();
        using var caller = EnterSession();
        await Grant();
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["slug"] = JsonSerializer.SerializeToElement(Slug.Value),
            ["revision"] = JsonSerializer.SerializeToElement(1),
        };

        var result = await HostWorkflowTools.Call(HostWorkflowTools.Activate, services, args, Token);

        Assert.False(result.IsError);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        _ = (await _rig.Workflows.Pause(Id, Token)).Value;
        var retry = await HostWorkflowTools.Call(HostWorkflowTools.Activate, services, args, Token);
        Assert.Equal("SND-AUTH-002", Structured(retry)["code"]!.GetValue<string>());
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        _ = Assert.Single(_rig.Recorded(EventTypes.WorkflowActivated));
    }

    [Theory]
    [InlineData("other", 1, "", 1)]
    [InlineData("drift-check", 2, "", 1)]
    [InlineData("drift-check", 1, "x", 1)]
    [InlineData("drift-check", 1, "", null)]
    public async Task Session_needs_the_exact_slug_revision_and_hash(string slug, int revision, string suffix, int? requested)
    {
        await _rig.Seed();
        await Grant(slug, revision, suffix);
        using var caller = EnterSession();

        var result = await Activate().Handle(new ActivateWorkflowRequest(Slug, requested, "session:s1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task A_session_that_activates_is_refused_and_the_workflow_stays_off()
    {
        await _rig.Seed();
        using var caller = EnterSession();

        var result = await Activate().Handle(new ActivateWorkflowRequest(Slug, Revision: null, "session:s1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        Assert.Empty(_rig.Recorded(EventTypes.WorkflowActivated));
    }

    [Fact]
    public async Task A_session_that_pauses_is_refused_and_the_workflow_stays_on()
    {
        await _rig.Seed();
        _ = (await _rig.Workflows.Activate(Id, 1, Token)).Value;
        using var caller = EnterSession();

        var result = await Pause().Handle(new PauseWorkflowRequest(Slug, "session:s1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        Assert.Empty(_rig.Recorded(EventTypes.WorkflowPaused));
    }

    [Fact]
    public async Task The_owner_still_activates_and_pauses()
    {
        await _rig.Seed();
        using var caller = EnterHuman();

        var on = await Activate().Handle(new ActivateWorkflowRequest(Slug, Revision: null, "human:cli"), Token);
        var off = await Pause().Handle(new PauseWorkflowRequest(Slug, "human:cli"), Token);

        Assert.True(on.IsSuccess);
        Assert.True(off.IsSuccess);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task workflow_activate_and_workflow_pause_refuse_a_session_with_SND_AUTH_002()
    {
        await _rig.Seed();
        await using var services = Services();
        using var caller = EnterSession();

        var activate = await Call(services, HostWorkflowTools.Activate);
        var pause = await Call(services, HostWorkflowTools.Pause);

        Assert.All([activate, pause], static r => Assert.True(r.IsError));
        Assert.All([activate, pause], static r => Assert.Equal("SND-AUTH-002", Structured(r)["code"]!.GetValue<string>()));
    }
}
