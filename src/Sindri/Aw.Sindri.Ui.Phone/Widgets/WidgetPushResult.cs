namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>What iOS is told about a silent notification.</summary>
internal enum WidgetPushResult
{
    /// <summary>Nothing was read.</summary>
    NoData,

    /// <summary>The widgets have something newer.</summary>
    NewData,

    /// <summary>The computer didn't answer.</summary>
    Failed,
}
