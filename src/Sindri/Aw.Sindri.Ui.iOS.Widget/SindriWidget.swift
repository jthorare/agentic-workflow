import SwiftUI
import WidgetKit

#if !WIDGET_CHECK
@main
#endif
struct SindriWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "SindriWidget", provider: SindriTimeline()) { SindriWidgetView(entry: $0) }
            .configurationDisplayName("Sindri")
            .description("What waits for you on your computers.")
            .supportedFamilies([.systemSmall, .systemMedium, .systemLarge, .accessoryCircular, .accessoryRectangular, .accessoryInline])
    }
}

struct SindriWidgetView: View {
    @Environment(\.widgetFamily) private var family
    let entry: SindriEntry

    var body: some View {
        WidgetFace(entry: entry, family: family)
            .containerBackground(.fill.tertiary, for: .widget)
    }
}

struct WidgetFace: View {
    let entry: SindriEntry
    let family: WidgetFamily

    var body: some View {
        Group {
            if let computer = entry.computer {
                switch family {
                case .systemMedium: MediumWidgetView(entry: entry, computer: computer)
                case .systemLarge: LargeWidgetView(entry: entry, computer: computer)
                case .accessoryCircular: CircularWidgetView(computer: computer)
                case .accessoryRectangular: RectangularWidgetView(entry: entry, computer: computer)
                case .accessoryInline: InlineWidgetView(computer: computer)
                default: SmallWidgetView(entry: entry, computer: computer)
                }
            } else {
                NoComputerView(family: family)
            }
        }
        // The fixed frame of a widget holds text up to about 1.6 times the normal size.
        .dynamicTypeSize(...DynamicTypeSize.accessibility1)
    }
}
