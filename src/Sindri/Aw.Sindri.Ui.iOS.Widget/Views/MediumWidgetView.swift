import AppIntents
import SwiftUI
import WidgetKit

// About 123 to 137 points high: one header, then one or two rows.
struct MediumWidgetView: View {
    let entry: SindriEntry
    let computer: WidgetSnapshot.Computer

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                ComputerButton(entry: entry, computer: computer)
                Text("\(computer.needsYouCount)").font(.title2.weight(.bold).monospacedDigit()).widgetAccentable()
                    .accessibilityLabel(computer.waiting)
                Button(intent: AskMateIntent(computerId: computer.computerId)) {
                    Image(systemName: "message.fill").font(.body).widgetAccentable()
                        .frame(width: WidgetSize.touch, height: WidgetSize.touch)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Ask Mate")
            }
            WorkRows(list: .needsYou, computer: computer, most: 2)
        }
    }
}
