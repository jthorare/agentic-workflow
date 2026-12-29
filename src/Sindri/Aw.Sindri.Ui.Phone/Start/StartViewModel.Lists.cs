using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <content>The two rows with their lists. Their objects stay, and only what shows changes.</content>
internal sealed partial class StartViewModel
{
    private void Draw()
    {
        if (Rows.Count == 0)
        {
            Rows = [new(StartWords.Repo, new PhoneCommand(() => Toggle(0))), new(StartWords.Agent, new PhoneCommand(() => Toggle(1)))];
        }

        var repos = Listed(Repos, [.. _repos.Select(static r => r.Name)], name => Pick(_repos.FirstOrDefault(r => Same(r.Name, name)), _agent));
        foreach (var (choice, repo) in repos.Zip(_repos))
        {
            choice.Show(repo.Name, reason: null, Same(repo.Name, _repo?.Name));
        }

        var agents = Listed(Agents, [.. _agents.Select(static a => a.Id)], id => Pick(_repo, _agents.FirstOrDefault(a => Same(a.Id, id))));
        foreach (var (choice, agent) in agents.Zip(_agents))
        {
            choice.Show(agent.Label, StartWords.NotReady(agent), Same(agent.Id, _agent?.Id));
        }

        Rows[0].Show(_repo?.Name ?? string.Empty, _listed == 0, repos);
        Rows[1].Show(_agent?.Label ?? string.Empty, _listed == 1, agents);
    }

    private static bool Same(string name, string? other) => string.Equals(name, other, StringComparison.Ordinal);

    // why: a choice that is still there keeps its object, so that the row can keep its button
    private static IReadOnlyList<StartChoice> Listed(IReadOnlyList<StartChoice> now, IReadOnlyList<string> keys, Action<string> pick) =>
        now.Select(static c => c.Key).SequenceEqual(keys, StringComparer.Ordinal)
            ? now
            : [.. keys.Select(key => now.FirstOrDefault(c => Same(c.Key, key)) ?? new StartChoice(key, new PhoneCommand(() => pick(key))))];

    // one list at a time
    private void Toggle(int row)
    {
        _listed = _listed == row || !CanEdit ? null : row;
        Draw();
    }

    private void Pick(StartRepoView? repo, StartAgentView? agent)
    {
        if (CanEdit)
        {
            (_repo, _agent, _picked, _listed, Status) = (repo, agent, true, null, null);
            (_wantedRepo, _wantedAgent) = (repo?.Name ?? _wantedRepo, agent?.Id);
            Draw();
            Changed();
        }
    }
}
