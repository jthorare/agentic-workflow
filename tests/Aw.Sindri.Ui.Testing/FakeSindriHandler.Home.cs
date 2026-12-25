namespace Aw.Sindri.Ui.Testing;

/// <summary>The Home read route of <see cref="FakeSindriHandler"/> (home spec §8): GET /sindri/home with optional cursor and channel=minion.</summary>
internal sealed partial class FakeSindriHandler
{
    private async Task<HttpResponseMessage> HomeRoute(Uri uri, long sequence, CancellationToken cancellationToken)
    {
        var cursor = Query(uri, "after");
        if (string.Equals(Query(uri, "channel"), "minion", StringComparison.Ordinal))
        {
            var answer = server.HomeMinionAnswer(cursor);
            return Answer(Counted(await server.HomeMinion(uri, cursor, sequence, cancellationToken), answer));
        }

        var owner = server.HomeAnswer(cursor);
        return Answer(Counted(await server.Home(uri, cursor, sequence, cancellationToken), owner));
    }
}
