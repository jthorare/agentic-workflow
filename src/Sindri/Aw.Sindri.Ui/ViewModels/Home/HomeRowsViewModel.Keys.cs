using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>The split keys (<see cref="HomeRowsViewModel"/>, continued; home spec §7.4): [ and ] step through the offered tabs and go round, 1 to 5 jump to a split.</summary>
internal sealed partial class HomeRowsViewModel
{
    private const int DigitSplits = 5;   // All to Agents; the Minion tab has no digit

    /// <summary>Takes one of the split keys. Before the first read there is no tab, so the key is taken and nothing moves.</summary>
    /// <param name="key">"[", "]" or a digit.</param>
    /// <returns>True when the key is a split key.</returns>
    internal bool PressSplitKey(string key)
    {
        if (key is "[" or "]")
        {
            Step(string.Equals(key, "]", StringComparison.Ordinal) ? 1 : -1);
            return true;
        }

        if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var digit) || digit is < 1 or > DigitSplits)
        {
            return false;
        }

        if (Tabs.Count > 0)
        {
            Select(HomeSplits.InOrder[digit - 1]);
        }

        return true;
    }

    /// <summary>Selects the tab beside the selected one; past either end it goes round.</summary>
    /// <param name="by">1 for the next tab, -1 for the one before.</param>
    internal void Step(int by)
    {
        if (Tabs.Count > 0)
        {
            Select(Tabs[(Tabs.IndexOf(_tabs[Split]) + by + Tabs.Count) % Tabs.Count].Split);
        }
    }
}
