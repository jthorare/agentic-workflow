#pragma warning disable CA1822, IDE0060, MA0182 // why: a stub for the red run
using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The end of the chat's lines, the part that is built.</summary>
internal sealed class MateTail : ObservableCollection<object>
{
    internal MateTail(ObservableCollection<object> source, Func<bool> follows, int size)
        : base(source)
    {
    }

    /// <summary>Gets how many lines before the first one here are not built.</summary>
    internal int Hidden { get; }

    internal void Older(int count)
    {
    }

    internal void Detach()
    {
    }
}
