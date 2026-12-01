using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The contract (<see cref="SindriApiContract"/>, continued): the ranked search route answers its golden and sends the words and the limit, fake and client alike (#4434).</summary>
public abstract partial class SindriApiContract
{
    [Fact]
    public async Task ContextSearch_answers_the_ranked_hits_of_the_golden_and_sends_the_words_the_limit_and_the_repo()
    {
        var server = new FakeSindriApi();
        var api = Reach(server);

        var view = (await api.ContextSearch(_api, new ContextSearchQuery("tab manager", Limit: 5, Repo: "aw-split-panes"), Token)).Value;

        Expect.Equal(("v1", 2, "feature:tabs.tab-manager"), (view.MapVersion, view.Total, view.Hits[0].Key));
        Expect.Equal(new ContextSearchQuery("tab manager", 5, "aw-split-panes"), server.ContextSearchAsked[^1]);
    }
}
