using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.ViewModels.Toast;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The line about agents that ended together (<see cref="ShellViewModel"/>, continued; issue 7063), on Home and on the board.</summary>
internal sealed partial class ShellViewModel
{
    private static readonly HashSet<string?> _endedTogetherPages = new(StringComparer.Ordinal) { nameof(IsHome), nameof(IsBoardShown), nameof(IsPageVisible) };

    /// <summary>The line.</summary>
    public EndedTogetherViewModel EndedTogether { get; private set; }

    /// <summary>True where the line shows.</summary>
    public bool IsEndedTogetherShown => EndedTogether.HasAgents && (IsHome || IsBoardShown) && IsPageVisible;

    [MemberNotNull(nameof(EndedTogether))]
    private void InitEndedTogether()
    {
        EndedTogether = new EndedTogetherViewModel(Health.ApiUrl, _api, _clock, count => ShowToast(new ToastMessage(Labels.ComingBack(count))))
        {
            Dismissed = group => Remember(p => p with { EndedTogetherDismissed = group }),
        };
        EndedTogether.PropertyChanged += (_, _) => Changed(nameof(IsEndedTogetherShown));
        PropertyChanged += (_, e) =>
        {
            if (_endedTogetherPages.Contains(e.PropertyName))
            {
                Changed(nameof(IsEndedTogetherShown));
            }
        };
        Health.Follow((_, ct) => EndedTogether.Follow(ct));
    }
}
