using Aw.Kernel.Json;
using Aw.Sindri.Features.Instructions;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.Instructions;

/// <summary>A new command line talks to a Sindri that hasn't restarted yet, whose answers name no version.</summary>
public sealed class StandingInstructionsOlderServeTests
{
    [Fact, Trait("Lane", "unit")]
    public void An_answer_without_a_version_is_still_read()
    {
        var options = SindriJson.CreateOptions();

        var saved = AwJson.Deserialize<SetStandingInstructionsResponse>("""{"board":null,"characters":9}"""u8, options);
        var texts = AwJson.Deserialize<GetStandingInstructionsResponse>("""{"all":"Use tabs.","board":""}"""u8, options);

        Assert.Equal(9, saved.Value.Characters);
        Assert.Null(saved.Value.Version);
        Assert.Equal("Use tabs.", texts.Value.All);
        Assert.Null(texts.Value.AllVersion);
    }
}
