using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The repositories the rail offers a card that has none (<see cref="BoardHubViewModel"/>, continued): a Start that Sindri refused with SND-WAKE-017.</summary>
internal sealed partial class BoardHubViewModel
{
    private readonly Dictionary<string, string> _repoChoices = new(StringComparer.Ordinal);   // by card
    private readonly HashSet<string> _cardsNeedingRepo = new(StringComparer.Ordinal);

    /// <summary>The profile's repositories.</summary>
    public ObservableCollection<string> RailRepos { get; } = [];

    /// <summary>True when the selected card was refused for want of a repository and one can be chosen.</summary>
    public bool ShowRailRepo => SelectedCard is { Id: var id } && _cardsNeedingRepo.Contains(id) && RailRepos.Count > 0;

    /// <summary>The repository the selected card's next Start names.</summary>
    public string? RailRepo
    {
        get => SelectedCard is { Id: var id } ? _repoChoices.GetValueOrDefault(id) : null;
        set
        {
            if (SelectedCard is not { Id: var id } || string.IsNullOrEmpty(value))
            {
                return;   // the list lets go of its choice when another card is opened; the card keeps its own
            }

            _repoChoices[id] = value;
            Changed(nameof(RailRepo));
        }
    }

    // false only when the profile is known to name no repository
    private async Task<bool> OfferRepos(string card)
    {
        if (_url is not { } url)
        {
            return true;
        }

        var setup = await _api.Setup(url, CancellationToken.None).ConfigureAwait(true);
        if (setup.IsError)
        {
            return true;
        }

        var repos = setup.Value.Steps.Where(static s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).SelectMany(static s => s.Items ?? []).Select(static i => i.Repo);
        Patch.To(RailRepos, [.. repos]);
        _ = _cardsNeedingRepo.Add(card);
        Changed(nameof(ShowRailRepo), nameof(RailRepo));
        return RailRepos.Count > 0;
    }
}
