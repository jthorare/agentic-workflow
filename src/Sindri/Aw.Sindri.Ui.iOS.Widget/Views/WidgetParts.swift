import AppIntents
import SwiftUI
import WidgetKit

enum WidgetSize {
    static let touch: CGFloat = 44
}

extension WidgetSnapshot.Computer {
    var waiting: String { "\(needsYouCount) \(needsYouCount == 1 ? "needs" : "need") you" }
}

// The computer's name, and the next one with a tap when there are more.
struct ComputerButton: View {
    let entry: SindriEntry
    let computer: WidgetSnapshot.Computer

    var body: some View {
        if entry.canCycle {
            Button(intent: CycleComputerIntent()) { name }
                .buttonStyle(.plain)
                .accessibilityLabel("\(computer.shownName). \(status.spoken)")
                .accessibilityHint("Shows the next computer")
        } else {
            name.accessibilityElement(children: .ignore).accessibilityLabel("\(computer.shownName). \(status.spoken)")
        }
    }

    private var status: WidgetStatus { WidgetStatus(entry: entry, computer: computer) }

    private var name: some View {
        HStack(spacing: 6) {
            VStack(alignment: .leading, spacing: 0) {
                Text(computer.shownName).font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.5).privacySensitive(!computer.isAll)
                if let line = status.line {
                    Text(line).font(.caption2).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.5)
                }
            }
            if entry.canCycle {
                Image(systemName: "chevron.up.chevron.down").font(.system(size: 11, weight: .semibold)).foregroundStyle(.secondary)
            }
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, minHeight: WidgetSize.touch, alignment: .leading)
        .contentShape(Rectangle())
    }
}

// Old rows are never shown as new ones.
struct WidgetStatus {
    let line: String?

    init(entry: SindriEntry, computer: WidgetSnapshot.Computer) {
        let at = entry.readAt.map { Calendar.current.isDate($0, inSameDayAs: entry.date)
            ? $0.formatted(date: .omitted, time: .shortened)
            : $0.formatted(.dateTime.day().month(.abbreviated)) }
        line = !computer.isOnline ? at.map { "Offline, read \($0)" } ?? "Offline" : entry.isStale ? at.map { "Read \($0)" } : nil
    }

    var spoken: String { line ?? "Up to date" }
}

// One line of work that opens its page on the computer it is from.
struct WorkRow: View {
    let item: WidgetSnapshot.Item
    let list: WidgetList
    let computer: WidgetSnapshot.Computer
    @ScaledMetric(relativeTo: .footnote) private var iconWidth = 20

    var body: some View {
        switch list {
        case .needsYou: Button(intent: OpenNeedsYouIntent(computerId: owner)) { line }.buttonStyle(.plain)
        case .reviews: Button(intent: OpenReviewsIntent(computerId: owner)) { line }.buttonStyle(.plain)
        case .boards: Button(intent: OpenBoardsIntent(computerId: owner)) { line }.buttonStyle(.plain)
        }
    }

    private var owner: String { item.computerId ?? computer.computerId }
    private var isUrgent: Bool { list == .needsYou && (item.highRisk == true || item.urgency == "pulse") }

    private var line: some View {
        HStack(spacing: 8) {
            Image(systemName: isUrgent ? "exclamationmark.circle.fill" : list.symbol)
                .font(.footnote)
                .foregroundStyle(isUrgent ? AnyShapeStyle(.orange) : AnyShapeStyle(.secondary))
                .widgetAccentable(isUrgent)
                .frame(width: iconWidth)
            Text(item.title).font(.subheadline).lineLimit(1).privacySensitive()
            Spacer(minLength: 0)
            if computer.isAll, let name = item.computerName {
                Text(name).font(.caption2).foregroundStyle(.secondary).lineLimit(1).privacySensitive().minimumScaleFactor(0.7).frame(maxWidth: 80, alignment: .trailing)
            }
        }
        .frame(maxWidth: .infinity, minHeight: WidgetSize.touch, alignment: .leading)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

// As many rows as the frame holds. ViewThatFits takes the first that does.
struct WorkRows: View {
    let list: WidgetList
    let computer: WidgetSnapshot.Computer
    let most: Int

    var body: some View {
        let items = computer.items(list)
        if items.isEmpty {
            Text(computer.count(list) == 0 ? list.nothing : "\(computer.count(list)) in Sindri")
                .font(.subheadline).foregroundStyle(.secondary).lineLimit(2)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        } else {
            ViewThatFits(in: .vertical) {
                ForEach((1...most).reversed(), id: \.self) { rows in
                    VStack(spacing: 0) {
                        ForEach(items.prefix(rows), id: \.id) { WorkRow(item: $0, list: list, computer: computer) }
                    }
                }
            }
            .frame(maxHeight: .infinity, alignment: .top)
        }
    }
}

struct NoComputerView: View {
    let family: WidgetFamily

    var body: some View {
        switch family {
        case .accessoryInline: Label("Open Sindri", systemImage: "desktopcomputer")
        case .accessoryCircular: Image(systemName: "desktopcomputer").font(.title2).accessibilityLabel("Open Sindri to add a computer")
        case .accessoryRectangular: Text("Open Sindri to add a computer").font(.headline).minimumScaleFactor(0.7).frame(maxWidth: .infinity, alignment: .leading)
        default:
            ViewThatFits(in: .vertical) {
                VStack(alignment: .leading, spacing: 8) {
                    Image(systemName: "desktopcomputer").font(.title2).foregroundStyle(.secondary).widgetAccentable()
                    Text("Nothing to show yet").font(.headline)
                    Text("Open Sindri and connect to a computer.").font(.caption).foregroundStyle(.secondary)
                }
                Text("Open Sindri and connect to a computer.").font(.subheadline)
                Text("Open Sindri and connect to a computer.").font(.subheadline).minimumScaleFactor(0.6)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        }
    }
}
