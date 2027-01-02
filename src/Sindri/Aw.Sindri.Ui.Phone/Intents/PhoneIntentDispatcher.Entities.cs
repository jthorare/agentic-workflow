namespace Aw.Sindri.Ui.Phone.Intents;

internal sealed partial class PhoneIntentDispatcher
{
    private IntentResponse Computers()
    {
        var computers = _book.Data.Computers
            .OrderByDescending(static saved => saved.LastConnected ?? DateTimeOffset.MinValue)
            .ThenByDescending(static saved => saved.HasKey)
            .Select(saved => new IntentSnippetItem(saved.Computer.Id.Value, _formatter.Scrub(saved.Computer.Name)));
        return new IntentResponse(Ok: true, string.Empty) { Items = [.. computers] };
    }

    // Entity resolution needs every id, including boards beyond the spoken summary's five titles.
    private Task<IntentResponse> BoardsAsync(IntentRequest request, CancellationToken token) =>
        ExecuteReadAsync(
            "ListBoards",
            request.ComputerId,
            static (ctx, ct) => ctx.Api.ListBoards(ctx.Address, ct),
            (list, ctx) => new IntentResponse(Ok: true, string.Empty)
            {
                ComputerId = ctx.Saved.Computer.Id.Value,
                Items = [.. (list.Boards ?? []).Select(board => new IntentSnippetItem(board.Id, _formatter.Scrub(board.Name)))],
            },
            token);
}
