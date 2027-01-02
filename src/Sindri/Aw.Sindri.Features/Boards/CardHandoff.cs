using Aw.Context.Core.Trust;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Handoff;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the new agent of a switched card is told about the work (issue 5696): the five lines of a handoff, where the work is, and the old agent's last message. All of it is data.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardHandoff(IAgentConversations conversations, IBranchTips tips)
{
    private const int MostSaid = 6000;
    private const string Unknown = "unknown";

    /// <summary>The handoff, fenced.</summary>
    internal async ValueTask<string> Of(BoardCardDetail card, LaunchTakeover place, CancellationToken cancellationToken)
    {
        var branch = await tips.Current(place.Folder, cancellationToken).ConfigureAwait(false);
        var pushed = branch is null ? null : await tips.Pushed(place.Folder, branch, cancellationToken).ConfigureAwait(false);
        var name = CardAgents.Name(place.Old.Target.Value);
        var brief = new ColdSwitchBrief(
            Line(card.Card.Title), $"{name} worked on this card and was stopped. Its files are as it left them.", "none named",
            "Run git status and read the newest commits, then do what the owner adds.", "none").Render();
        var work = $"{brief}\nwork:\nbranch: {branch ?? Unknown}\nworktree: {place.Folder}\nlastPushedCommit: {pushed ?? "none known"}";
        return $"Handoff: {Fenced("sindri:handoff", work)} {await Said(place.Old, cancellationToken).ConfigureAwait(false)}";
    }

    private async ValueTask<string> Said(LaunchRow old, CancellationToken cancellationToken)
    {
        var said = old.ResumableId is { } session ? await conversations.Read(session.Value, old.Target, cancellationToken).ConfigureAwait(false) : null;
        return said?.Text is { Length: > 0 } text
            ? $"The earlier agent's last message: {Fenced("agent:transcript", End(text))}"
            : "Sindri can't read the earlier agent's conversation, so look at the files and commits.";
    }

    // why: where it stopped is at the end; half of a surrogate pair is never kept
    private static string End(string text)
    {
        if (text.Length <= MostSaid)
        {
            return text;
        }

        var end = text[^MostSaid..];
        return "…" + (char.IsLowSurrogate(end[0]) ? end[1..] : end);
    }

    private static string Fenced(string source, string text) => UntrustedFence.Wrap(source, author: null, text);

    private static string Line(string title)
    {
        var line = new string([.. title.Select(static c => char.IsControl(c) ? ' ' : c)]).Trim();
        return line.Length == 0 ? Unknown : UntrustedFence.Cap(line, ColdSwitchBrief.MaxLine);
    }
}
