using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Context page in the shell (<see cref="ShellViewModel"/>, continued; U9a owns this file after U9a0).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Context page.</summary>
    public ContextPageViewModel Context { get; private set; }

    /// <summary>True when the page in view pins its own head and scrolls its own rows: Projects, and Context on its Files view (#3675). The pages' scroller stops scrolling while it shows.</summary>
    public bool IsFixedPage => IsProjects || (IsContext && Context.ShowFiles);

    // Everything the page needs once it exists (ShellViewModel's constructor calls this one line); a stage adds its wiring here, not in the constructor.
    [MemberNotNull(nameof(Context))]
    private void InitContext(ISindriApi api, IClipboard clipboard, ILauncher launcher)
    {
        var writes = new ProfileWriteFlow(api, Health.ApiUrl, _clock);
        Context = new ContextPageViewModel(new ContextPorts(api, Health.ApiUrl, clipboard, _clock, Health.Catalog, Health.Follow, launcher, new PageWrites(writes, api, Health.ApiUrl), writes, OpenPinSheet, Prefs: _store));
        WirePageSheet();
        WireAddSeveralPages();
        PinSheetClosed += (_, e) => _ = Context.PinSheetClosed(e.Written, CancellationToken.None);   // a written pin shows its new state, and focus goes back to the button that opened the sheet
        Context.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ContextPageViewModel.ShowFiles), StringComparison.Ordinal))
            {
                OnChanged(nameof(IsFixedPage));
            }
        };
        Context.JobRequested += (_, e) => Navigate(e.Link);   // the Building overlay's "View build job"
    }
}
