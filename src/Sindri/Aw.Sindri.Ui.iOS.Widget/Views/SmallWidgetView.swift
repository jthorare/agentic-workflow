import AppIntents
import SwiftUI
import WidgetKit

struct SmallWidgetView: View {
    let entry: SindriEntry
    let computer: WidgetSnapshot.Computer

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ComputerButton(entry: entry, computer: computer)
            Button(intent: OpenNeedsYouIntent(computerId: computer.needsYou.first?.computerId ?? computer.computerId)) {
                // Large text leaves no room for three lines: the number then stands beside its words.
                ViewThatFits(in: .vertical) {
                    VStack(alignment: .leading, spacing: 0) {
                        count(.largeTitle)
                        waits
                        reviews
                    }
                    VStack(alignment: .leading, spacing: 0) {
                        HStack(alignment: .firstTextBaseline, spacing: 6) {
                            count(.title2)
                            waits
                        }
                        reviews
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottomLeading)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel("\(computer.waiting), \(computer.reviewsWaitingCount) to review")
            .accessibilityHint("Opens Needs You")
        }
    }

    private func count(_ font: Font) -> some View {
        Text("\(computer.needsYouCount)").font(font.weight(.bold).monospacedDigit()).lineLimit(1).widgetAccentable()
    }

    private var waits: some View { Text("Needs You").font(.subheadline).lineLimit(1).minimumScaleFactor(0.7) }

    private var reviews: some View {
        Text("\(computer.reviewsWaitingCount) to review").font(.caption).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.7)
    }
}
