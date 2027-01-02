using Aw.Kernel.Registration;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>When this process last started the Mate, so a look does not read a collector pass from before that start as the new session (issue 5966).</summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class MateStarts
{
    private volatile bool _switchWaits;

    /// <summary>The end of the last start, or null when none ran here.</summary>
    internal DateTimeOffset? Last { get; set; }

    /// <summary>A successful start whose record could not be written. Only accessed under the start gate.</summary>
    internal MateRecord? Unsaved { get; set; }

    /// <summary>True while a switch waits for the running answer to end, so the next look comes soon (issue 5696).</summary>
    internal bool SwitchWaits
    {
        get => _switchWaits;
        set => _switchWaits = value;
    }
}
