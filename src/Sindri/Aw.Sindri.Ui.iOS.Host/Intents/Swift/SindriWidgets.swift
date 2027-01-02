import WidgetKit

// Called by WidgetFile.cs after the shared file changed. Any thread.
@_cdecl("sindri_widgets_reload")
public func reloadWidgets() {
    WidgetCenter.shared.reloadAllTimelines()
}
