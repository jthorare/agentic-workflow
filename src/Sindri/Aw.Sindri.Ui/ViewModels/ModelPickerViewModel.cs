using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels;

#pragma warning disable CA1822, MA0041, IDE0060 // the empty class of the red tests
/// <summary>The agent that answers in one place, and the list to pick another one from (issue 5696).</summary>
internal sealed class ModelPickerViewModel(ISindriApi api, Func<Uri?> url, Func<string, CancellationToken, Task<bool>> choose) : ObservableObject
{
    public bool IsShown => false;

    public bool IsOpenable => true;

    public string Text => string.Empty;

    public string Name => string.Empty;

    public string Tip => string.Empty;

    public IReadOnlyList<PickerGroup> Groups => [];

    public string? SelectedId => null;

    public string StatusText => string.Empty;

    public bool HasStatus => false;

    public bool CanTryAgain => false;

    internal void Show(ModelPickerPlace? place) => _ = (place, api, url, choose, this);

    internal Task Load(CancellationToken cancellationToken) => Task.CompletedTask;

    internal Task Choose(string agent, CancellationToken cancellationToken) => Task.CompletedTask;
}
