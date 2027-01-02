using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CreateItem;

namespace Aw.Sindri.Host.Endpoints;

internal static class CreateItemEndpoint
{
    internal static RouteGroupBuilder MapCreateItem(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/items", static async (Contracts.CreateItemRequest body,
            IService<CreateItemRequest, ItemCreatedResponse> service, CancellationToken ct) =>
        {
            var command = Bind(body);
            if (command.IsError)
            {
                return HttpResults.Problem(command.Error);
            }

            var result = await service.Handle(command.Value, ct).ConfigureAwait(false);
            return result.IsError ? HttpResults.Problem(result.Error) : TypedResults.Ok(Project(result.Value));
        }).WithContract<Contracts.CreateItemRequest, Contracts.ItemCreatedView>();
        return group;
    }

    private static Contracts.ItemCreatedView Project(ItemCreatedResponse answer)
    {
        var commandId = answer.Accepted.CommandId.Value.ToString("D", CultureInfo.InvariantCulture);
        return new Contracts.ItemCreatedView(new Contracts.CommandAcceptedView(commandId, answer.Accepted.Sequence), answer.ItemId.Value, answer.Warning);
    }

    private static Result<CreateItemRequest> Bind(Contracts.CreateItemRequest body)
    {
        RepoName? repo = null;
        if (body.Repo is { } name)
        {
            if (!RepoName.TryFrom(name, out var parsed))
            {
                return SindriErrors.InvalidInput.With("Invalid repo name");
            }

            repo = parsed;
        }

        RecordKey? link = null;
        if (body.Link is { } key)
        {
            if (!RecordKey.TryFrom(key, out var parsed))
            {
                return SindriErrors.InvalidInput.With("Invalid tracker record key");
            }

            link = parsed;
        }

        return new CreateItemRequest(body.Title, repo, body.Body, link);
    }
}
