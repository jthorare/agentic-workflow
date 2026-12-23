using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Features.CreateMemory;
using Aw.Sindri.Features.ForgetMemoryFact;
using Aw.Sindri.Features.WriteMemoryFact;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Memory;

namespace Aw.Sindri.Tests.Memory;

/// <summary>The reserved memories (Boards PR 7): the owner and agent sessions create, write to and forget 'standing-instructions' and 'router-corrections'; a workflow node and the host get SND-AUTH-002.</summary>
[Lane(TestLane.Unit)]
public sealed class ReservedMemoryAuthAndArchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Reserved => new()
    {
        { "standing-instructions", "service" }, { "router-corrections", "service" },
        { "standing-instructions", "none" }, { "router-corrections", "none" },
    };

    private static void Enter(MemoryHarness h, string who, out IDisposable? entered)
    {
        entered = who switch
        {
            "service" => h.Callers.Enter(A.Caller().Service("workflow").Build()),
            _ => null,
        };
    }

    [Theory]
    [MemberData(nameof(Reserved))]
    public async Task Create_of_a_reserved_memory_is_refused_for_anyone_but_the_owner(string name, string who)
    {
        var h = new MemoryHarness();
        Enter(h, who, out var entered);
        using var scope = entered;

        var result = await h.Create().Handle(new CreateMemoryRequest(name, Description: null), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(h.Store.AllFacts);
    }

    [Theory]
    [MemberData(nameof(Reserved))]
    public async Task Write_to_a_reserved_memory_is_refused_for_anyone_but_the_owner(string name, string who)
    {
        var h = new MemoryHarness();
        Enter(h, who, out var entered);
        using var scope = entered;

        var result = await h.Write().Handle(new WriteMemoryFactRequest(name, "ship fast", [], ExpiresAt: null, Provenance: null), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(h.Store.AllFacts);
    }

    [Theory]
    [MemberData(nameof(Reserved))]
    public async Task Forget_in_a_reserved_memory_is_refused_for_anyone_but_the_owner(string name, string who)
    {
        var h = new MemoryHarness();
        using (h.Callers.Enter(A.Caller().Human().Build()))
        {
            await h.Memory(name);
            _ = await h.Store.Add(MemorySamples.Fact("a", "alpha", memory: MemoryName.Parse(name).Value), Token);
        }

        Enter(h, who, out var entered);
        using var scope = entered;
        var result = await h.Forget().Handle(new ForgetMemoryFactRequest(name, Fact: "a", Tag: null, Expired: false), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        _ = Assert.Single(h.Store.AllFacts);
    }

    [Theory]
    [InlineData("standing-instructions")]
    [InlineData("router-corrections")]
    public async Task The_owner_creates_writes_and_forgets_a_reserved_memory(string name)
    {
        var h = new MemoryHarness();
        using var owner = h.Callers.Enter(A.Caller().Human().Build());

        var created = await h.Create().Handle(new CreateMemoryRequest(name, Description: null), Token);
        var written = await h.Write().Handle(new WriteMemoryFactRequest(name, "ship fast", [], ExpiresAt: null, Provenance: null), Token);
        var forgot = await h.Forget().Handle(new ForgetMemoryFactRequest(name, Fact: written.Value.Key, Tag: null, Expired: false), Token);

        Assert.True(created.IsSuccess);
        Assert.True(written.IsSuccess);
        Assert.Equal(1, forgot.Value.Deleted);
    }

    [Theory]
    [InlineData("standing-instructions")]
    [InlineData("router-corrections")]
    public async Task A_session_writes_a_reserved_memory(string name)
    {
        var h = new MemoryHarness();
        using var session = h.Callers.Enter(A.Caller().Launched().Build());

        var created = await h.Create().Handle(new CreateMemoryRequest(name, Description: null), Token);

        Assert.True(created.IsSuccess);
    }

    [Fact]
    public async Task Other_memory_names_stay_open_to_sessions()
    {
        var h = new MemoryHarness();
        using var session = h.Callers.Enter(A.Caller().Launched().Build());

        var created = await h.Create().Handle(new CreateMemoryRequest("team-notes", Description: null), Token);

        Assert.True(created.IsSuccess);
        Assert.False(ReservedMemoryNames.IsReserved(MemoryName.Parse("team-notes").Value));
    }
}
