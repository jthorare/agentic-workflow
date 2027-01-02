namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>How a read of one computer for the widgets ended.</summary>
internal enum WidgetReadState
{
    /// <summary>It answered.</summary>
    Answered,

    /// <summary>It couldn't be reached.</summary>
    Offline,

    /// <summary>It no longer knows this phone.</summary>
    AccessEnded,

    /// <summary>Nothing was asked, because the phone's key couldn't be read.</summary>
    NotAsked,
}
