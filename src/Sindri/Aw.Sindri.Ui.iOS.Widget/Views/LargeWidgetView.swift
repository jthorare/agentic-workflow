import AppIntents
import SwiftUI
import WidgetKit

struct LargeWidgetView: View {
    let entry: SindriEntry
    let computer: WidgetSnapshot.Computer

    var body: some View {
        VStack(spacing: 0) {
            ComputerButton(entry: entry, computer: computer)
            HStack(spacing: 4) {
                ForEach(WidgetList.allCases, id: \.self) { list in
                    Button(intent: SwitchWidgetViewIntent(list)) { tab(list) }
                        .buttonStyle(.plain)
                        .accessibilityLabel("\(list.title), \(computer.count(list))")
                        .accessibilityAddTraits(list == entry.list ? .isSelected : [])
                }
            }
            WorkRows(list: entry.list, computer: computer, most: 5)
            HStack(spacing: 8) {
                Button(intent: AskMateIntent(computerId: computer.computerId)) { action("Mate", "message.fill") }
                Button(intent: OpenReviewsIntent(computerId: computer.reviews.first?.computerId ?? computer.computerId)) { action("Reviews", "checklist") }
                Button(intent: RefreshWidgetIntent()) { action("Refresh", "arrow.clockwise") }
            }
            .buttonStyle(.plain)
        }
    }

    private func tab(_ list: WidgetList) -> some View {
        VStack(spacing: 0) {
            Text("\(computer.count(list))").font(.headline.monospacedDigit()).widgetAccentable()
            Text(list.title).font(.caption2).lineLimit(1).minimumScaleFactor(0.6).padding(.horizontal, 6)
        }
        .foregroundStyle(list == entry.list ? .primary : .secondary)
        .frame(maxWidth: .infinity, minHeight: WidgetSize.touch)
        .background(list == entry.list ? AnyShapeStyle(.fill.secondary) : AnyShapeStyle(.clear), in: RoundedRectangle(cornerRadius: 10))
        .contentShape(Rectangle())
    }

    private func action(_ title: String, _ symbol: String) -> some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: 4) {
                Image(systemName: symbol).font(.footnote).widgetAccentable()
                Text(title)
            }
            Text(title)
            Text(title).minimumScaleFactor(0.6)
        }
        .font(.footnote.weight(.medium)).lineLimit(1).padding(.horizontal, 6)
        .frame(maxWidth: .infinity, minHeight: WidgetSize.touch)
        .background(.fill.tertiary, in: RoundedRectangle(cornerRadius: 10))
        .contentShape(Rectangle())
    }
}
