using Aw.Connectors.Core;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.IndexSources;

namespace Aw.Sindri.Tests.IndexSources;

/// <summary>A record feed whose source refuses the token says so (#5742), so the remembered one is dropped and the next pull reads the store.</summary>
[Lane(TestLane.Unit)]
public sealed class RefusedTokenFeedTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Only_a_refused_token_is_reported(bool refused, int reported)
    {
        var told = 0;
        var error = refused ? ConnectorsErrors.Unauthorized.With("refused") : ConnectorsErrors.Unreachable.With("down");
        var feed = new ConnectorFeed(SourceId.From("github"), new Refusing(error), static _ => null) { TokenRefused = () => told++ };

        var read = await feed.Pull(new RecordPull(After: null, Limit: 10, NotBefore: null), TestContext.Current.CancellationToken);

        Assert.Equal(error.Code, read.Error.Code);
        Assert.Equal(reported, told);
    }

    private sealed class Refusing(Error error) : IConnector
    {
        public ConnectorDescription Describe() => new("github", "GitHub");

        public ValueTask<Result<ConnectorPage>> Pull(Connectors.Core.SourceCursor? after, int limit, DateTimeOffset? before, CancellationToken cancellationToken) => ValueTask.FromResult<Result<ConnectorPage>>(error);

        public ValueTask<Result<IReadOnlyDictionary<string, string>>> Versions(IReadOnlyList<string> keys, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Probe(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
