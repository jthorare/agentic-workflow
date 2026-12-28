using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One stopped agent's card on the screen, the same object for as long as the agent is listed.</summary>
/// <param name="key">Which agent it is: the session's address or the lane's row.</param>
/// <param name="stop">What it says.</param>
internal sealed class UsageStopCard(string key, UsageStop stop) : ObservableObject
{
    /// <summary>Gets what the card says.</summary>
    public UsageStop Stop { get; internal set => Set(ref field, value); } = stop;

    /// <summary>Gets which agent it is.</summary>
    internal string Key { get; } = key;
}
