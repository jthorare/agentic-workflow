import SwiftUI
import WidgetKit

// iOS opens the app when one of these is tapped. A locked phone shows the counts and hides the titles.

struct CircularWidgetView: View {
    let computer: WidgetSnapshot.Computer

    var body: some View {
        ZStack {
            AccessoryWidgetBackground()
            VStack(spacing: 0) {
                Image(systemName: "tray.full").font(.caption)
                Text("\(computer.needsYouCount)").font(.title2.weight(.semibold).monospacedDigit()).minimumScaleFactor(0.5).lineLimit(1)
            }
            .widgetAccentable()
            .padding(6)
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(computer.waiting) in Sindri")
    }
}

struct RectangularWidgetView: View {
    let entry: SindriEntry
    let computer: WidgetSnapshot.Computer

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(computer.waiting).font(.headline).widgetAccentable()
            if let first = computer.needsYou.first {
                Text(first.title).font(.subheadline).privacySensitive()
            }
            Text(WidgetStatus(entry: entry, computer: computer).line ?? "\(computer.reviewsWaitingCount) to review").font(.caption).foregroundStyle(.secondary)
        }
        .lineLimit(1)
        .minimumScaleFactor(0.7)
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }
}

struct InlineWidgetView: View {
    let computer: WidgetSnapshot.Computer

    var body: some View {
        Label("\(computer.waiting), \(computer.reviewsWaitingCount) to review", systemImage: "tray.full")
    }
}
