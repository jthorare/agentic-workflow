using Aw.Meta.Core.Ids;
using Aw.Meta.Features.InboxDismiss;

namespace Aw.Meta.Host.Commands;

/// <summary>The 'inbox-dismiss' command.</summary>
internal static class InboxDismissCommand
{
    private const string NotOwner = "not-owner";

    internal static CommandEntry Entry { get; } = new(
        "inbox-dismiss",
        new CommandSpec("inbox-dismiss <id> (--reason <text> | --not-owner [--reason <text>]) [--json]", [], ["reason"], [NotOwner], Positionals: 1),
        NeedsConfig: true,
        Run);

    // --not-owner also marks the message "its sender is not the owner of this pull request" (#4608); only then may --reason be left out.
    private static Task<int> Run(CommandContext context)
    {
        var notOwner = context.Line.Has(NotOwner);
        if (!MessageId.TryFrom(context.Line.Positional(0), out var id))
        {
            return Task.FromResult(CommandOutput.Usage(context.Io, "the message id must not be blank", Entry.Spec.Usage));
        }

        if (!notOwner && context.Line["reason"] is null)
        {
            return Task.FromResult(CommandOutput.Usage(context.Io, "--reason is required unless --not-owner is given", Entry.Spec.Usage));
        }

        return CommandOutput.Call<DismissInboxRequest, DismissInboxResponse>(
            context,
            new DismissInboxRequest(id, context.Line["reason"] ?? string.Empty, notOwner),
            r => notOwner ? $"dismissed {r.Id.Value}, marked not the owner of its pull request" : $"dismissed {r.Id.Value}");
    }
}
