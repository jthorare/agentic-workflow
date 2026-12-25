namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Why a non-asking live session still needs the owner (#3082).</summary>
/// <param name="Kind">'limited' or 'recycle', as served.</param>
/// <param name="Rank">Lower needs the owner sooner (0 asking, 1 limited, 2 recycle).</param>
/// <param name="Reason">Plain words saying why.</param>
internal sealed record SessionNeedsYouView(string Kind, int Rank, string Reason);
